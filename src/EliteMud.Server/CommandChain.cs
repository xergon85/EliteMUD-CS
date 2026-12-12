namespace EliteMud.Server;

/// <summary>
/// The rest of a line of several commands, after the part that ran (legacy d->mult_input). It runs 3 pulses after that
/// part (comm.c:416), when the <see cref="InputPulse"/> has nothing newly typed to run instead.
/// </summary>
internal sealed class CommandChain
{
    private const int PulsesBetween = 3;

    private string? _rest;
    private int _pulsesLeft;

    /// <summary>Keeps what is left of the line, in place of any rest there was.</summary>
    public void Continue(string rest)
    {
        _rest = rest;
        _pulsesLeft = PulsesBetween;
    }

    public void Stop() => _rest = null;

    /// <summary>Counts a pulse.</summary>
    public void Pulse()
    {
        if (_pulsesLeft > 0)
        {
            _pulsesLeft--;
        }
    }

    /// <summary>Takes the rest once its pulses have passed, or null.</summary>
    public string? TakeDue()
    {
        if (_rest == null || _pulsesLeft > 0)
        {
            return null;
        }

        var rest = _rest;
        _rest = null;
        return rest;
    }
}
