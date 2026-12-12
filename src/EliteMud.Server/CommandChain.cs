namespace EliteMud.Server;

/// <summary>
/// The rest of a line of several commands, after the part that ran (legacy d->mult_input). As in legacy's game loop
/// (comm.c:411, 416), it runs the pulse after a typed line and 3 pulses after a part of the chain, when the
/// <see cref="InputPulse"/> has nothing newly typed to run instead.
/// </summary>
internal sealed class CommandChain
{
    private const int PulsesAfterTyped = 1;
    private const int PulsesAfterPart = 3;

    private string? _rest;
    private int _pulsesLeft;

    /// <summary>Keeps what is left of the line, in place of any rest there was.</summary>
    public void Continue(string rest) => _rest = rest;

    /// <summary>A newly typed line runs: the rest there was is thrown away.</summary>
    public void Typed()
    {
        _rest = null;
        _pulsesLeft = PulsesAfterTyped;
    }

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
        _pulsesLeft = PulsesAfterPart;
        return rest;
    }
}
