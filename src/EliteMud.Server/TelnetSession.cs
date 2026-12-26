using System.Net.Sockets;
using System.Text;
using System.Threading.Channels;
using Microsoft.Extensions.Logging;

namespace EliteMud.Server;

/// <summary>
/// One telnet connection. Output is queued and written by the session's own writer task, so sending never waits
/// on the network: game code can send while holding the game state gate (#61), and a client that stops reading
/// can't stall anyone else. A client too far behind (<see cref="MaxQueuedBytes"/>) is disconnected.
/// </summary>
internal sealed class TelnetSession
{
    /// <summary>Unsent output a session may build up before it is disconnected.</summary>
    internal const int MaxQueuedBytes = 1024 * 1024;

    /// <summary>Input kept until it makes a whole line. Legacy: MAX_RAW_INPUT_LENGTH.</summary>
    internal const int MaxRawInputLength = 512;

    /// <summary>The longest line; the rest is cut. Legacy: MAX_INPUT_LENGTH 256, less its terminating zero.</summary>
    internal const int MaxLineLength = 255;

    private const byte TelnetIac = 255;
    private const byte TelnetWill = 251;
    private const byte TelnetWont = 252;
    private const byte TelnetOptionEcho = 1;
    private const byte TelnetCommandLength = 3;
    private const byte Backspace = 8;

    private static readonly TimeSpan CloseFlushTimeout = TimeSpan.FromSeconds(2);

    private readonly NetworkStream _stream;
    private readonly ILogger<TelnetSession> _log;
    private readonly Encoding _encoding = Encoding.ASCII;
    private readonly Channel<byte[]> _output = Channel.CreateUnbounded<byte[]>(
        new UnboundedChannelOptions { SingleReader = true });
    private readonly Task _writer;
    private readonly byte[] _input = new byte[MaxRawInputLength];
    private readonly StringBuilder _line = new(MaxLineLength);
    private Queue<string> _givenBack = new();
    private int _inputLength;
    private int _telnetBytesToSkip;
    private bool _echoOff;
    private long _queuedBytes;
    private volatile bool _closed;

    public TelnetSession(NetworkStream stream, ILogger<TelnetSession> log)
    {
        _stream = stream;
        _log = log;
        _writer = Task.Run(WriteOutputAsync);
    }

    /// <summary>The session can't send any more: closed, too far behind, or the connection failed.</summary>
    public bool IsClosed => _closed;

    /// <summary>
    /// The next line the client typed, or null when the client is gone. Read as legacy's process_input (comm.c:1144):
    /// what follows the line stays for the next call, \r or \n ends a line (several in a row count as one), backspace
    /// removes the last character, and only printable ASCII is kept. A line over <see cref="MaxLineLength"/> is cut,
    /// and the client told; <see cref="MaxRawInputLength"/> bytes without a newline close the connection.
    /// </summary>
    public async ValueTask<string?> ReadLineAsync(CancellationToken cancellationToken)
    {
        if (_givenBack.TryDequeue(out var unused))
        {
            return unused;
        }

        while (true)
        {
            var line = TakeLine();
            if (line is not null)
            {
                return line;
            }

            if (_inputLength == MaxRawInputLength)
            {
                _log.LogWarning(
                    "[Session] Closing a connection: input overflow ({MaxRawInputLength} bytes without a newline)",
                    MaxRawInputLength);
                Abort();
                return null;
            }

            int bytesRead;
            try
            {
                bytesRead = await _stream.ReadAsync(_input.AsMemory(_inputLength), cancellationToken);
            }
            catch (Exception ex) when (_closed && ex is IOException or ObjectDisposedException or SocketException)
            {
                return null; // we dropped the connection ourselves (Abort): a disconnect, not an error
            }

            if (bytesRead == 0)
            {
                return null;
            }

            _inputLength = SkipTelnetCommands(_inputLength, bytesRead);
        }
    }

    /// <summary>
    /// Lines that were read and not used, such as those typed after a quit: the next calls of
    /// <see cref="ReadLineAsync"/> give them again, before anything else. Only for whoever reads the lines.
    /// </summary>
    public void GiveBack(IEnumerable<string> lines) => _givenBack = new Queue<string>(lines.Concat(_givenBack));

    /// <summary>
    /// Throws away everything the client has typed so far, read or not, so that the next line answers what it is asked
    /// after this. Only for whoever reads the lines.
    /// </summary>
    public void DiscardInput()
    {
        _givenBack.Clear();
        _inputLength = 0;
        try
        {
            // Only what has come by now: a client that never stops sending can't keep us here
            for (var left = _stream.Socket.Available; left > 0;)
            {
                var bytesRead = _stream.Read(_input, 0, Math.Min(left, _input.Length));
                if (bytesRead == 0)
                {
                    return;
                }

                SkipTelnetCommands(0, bytesRead); // one that is only half here ends in the next read
                left -= bytesRead;
            }
        }
        catch (Exception ex) when (ex is IOException or ObjectDisposedException or SocketException)
        {
            // The client is gone, which the next ReadLineAsync finds out
        }
    }

    public ValueTask SendLineAsync(string message, CancellationToken cancellationToken)
    {
        SendLine(message);
        return ValueTask.CompletedTask;
    }

    /// <summary>Queues a line for the session's writer; never blocks.</summary>
    public void SendLine(string message)
    {
        // Translate color codes (#X format) to ANSI escape sequences
        var translatedMessage = ColorTranslator.TranslateColors(ToTelnetLineEndings(message));
        Queue(_encoding.GetBytes(translatedMessage + "\r\n"));
    }

    /// <summary>
    /// Telnet needs "\r\n" for a new line; a bare "\n" (multi-line descriptions, StringBuilder.AppendLine on Linux)
    /// moves down without returning to the start of the line on some clients.
    /// </summary>
    internal static string ToTelnetLineEndings(string message) =>
        message.Contains('\n') ? message.Replace("\r\n", "\n").Replace("\n", "\r\n") : message;

    public ValueTask SendAsync(string message, CancellationToken cancellationToken)
    {
        Send(message);
        return ValueTask.CompletedTask;
    }

    /// <summary>Queues text for the session's writer; never blocks.</summary>
    public void Send(string message)
    {
        // Translate color codes (#X format) to ANSI escape sequences
        var translatedMessage = ColorTranslator.TranslateColors(ToTelnetLineEndings(message));
        Queue(_encoding.GetBytes(translatedMessage));
    }

    /// <summary>
    /// Turn the client's local echo on or off, e.g. off while a password is typed.
    /// "IAC WILL ECHO" tells the client the server echoes (so the client stops); "IAC WONT ECHO" undoes it.
    /// Legacy: echo_off() / echo_on() in utility.c
    /// </summary>
    public ValueTask SetEchoAsync(bool enabled, CancellationToken cancellationToken)
    {
        _echoOff = !enabled;
        Queue(new[] { TelnetIac, enabled ? TelnetWont : TelnetWill, TelnetOptionEcho });
        return ValueTask.CompletedTask;
    }

    /// <summary>
    /// Send what's still queued (waiting at most a moment), then stop the writer. Call before closing the socket,
    /// so last words (goodbye, ban message) still arrive.
    /// </summary>
    public async Task CloseAsync()
    {
        _output.Writer.TryComplete();
        await Task.WhenAny(_writer, Task.Delay(CloseFlushTimeout));
        _closed = true;
    }

    /// <summary>Wait until everything queued so far has been written (tests; at most a few seconds).</summary>
    internal async Task WaitUntilSentAsync()
    {
        var deadline = DateTime.UtcNow + CloseFlushTimeout;
        while (Interlocked.Read(ref _queuedBytes) > 0 && !IsClosed && DateTime.UtcNow < deadline)
        {
            await Task.Delay(5);
        }
    }

    private void Queue(byte[] payload)
    {
        if (IsClosed)
        {
            return;
        }

        if (Interlocked.Add(ref _queuedBytes, payload.Length) > MaxQueuedBytes)
        {
            _log.LogWarning(
                "[Session] Disconnecting a client that stopped reading ({MaxQueuedBytes} bytes unsent)", MaxQueuedBytes);
            Abort();
            return;
        }

        _output.Writer.TryWrite(payload);
    }

    private async Task WriteOutputAsync()
    {
        try
        {
            await foreach (var payload in _output.Reader.ReadAllAsync())
            {
                await _stream.WriteAsync(payload);
                Interlocked.Add(ref _queuedBytes, -payload.Length);
            }
        }
        catch (Exception ex) when (ex is IOException or ObjectDisposedException or SocketException)
        {
            // The client can't receive any more. Drop the connection, so the read loop ends and the character loses
            // the link, instead of running commands whose replies go nowhere
            Abort();
        }
    }

    /// <summary>Stop sending and drop the connection, so the read loop ends too.</summary>
    private void Abort()
    {
        _closed = true;
        _output.Writer.TryComplete();
        _stream.Socket.Close();
    }

    /// <summary>
    /// Removes telnet commands (IAC and the two bytes after it) from what was just read into the input, also one that
    /// began in an earlier read. Returns the input's new length.
    /// </summary>
    private int SkipTelnetCommands(int start, int count)
    {
        var kept = start;
        for (var cursor = start; cursor < start + count; cursor++)
        {
            if (_telnetBytesToSkip > 0)
            {
                _telnetBytesToSkip--;
            }
            else if (_input[cursor] == TelnetIac)
            {
                _telnetBytesToSkip = TelnetCommandLength - 1;
            }
            else
            {
                _input[kept++] = _input[cursor];
            }
        }

        return kept;
    }

    /// <summary>The first whole line in the input, taken out of it, or null if no newline has come yet.</summary>
    private string? TakeLine()
    {
        var input = _input.AsSpan(0, _inputLength);
        var newline = input.IndexOfAny((byte)'\r', (byte)'\n');
        if (newline < 0)
        {
            return null;
        }

        _line.Clear();
        var cursor = 0;
        for (; cursor < newline && _line.Length < MaxLineLength; cursor++)
        {
            var current = input[cursor];
            if (current == Backspace)
            {
                if (_line.Length > 0)
                {
                    _line.Length--;
                }
            }
            else if (current is >= (byte)' ' and <= (byte)'~')
            {
                _line.Append((char)current);
            }
        }

        var line = _line.ToString();
        // With echo off (a password) the line must not be shown
        if (cursor < newline && !_echoOff)
        {
            Queue(_encoding.GetBytes($"Line too long.  Truncated to:\r\n{line}\r\n"));
        }

        var rest = newline;
        while (rest < input.Length && input[rest] is (byte)'\r' or (byte)'\n')
        {
            rest++;
        }

        input[rest..].CopyTo(input);
        _inputLength -= rest;
        return line;
    }
}
