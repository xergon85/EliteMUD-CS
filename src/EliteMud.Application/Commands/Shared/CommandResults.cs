using EliteMud.Game;

namespace EliteMud.Application.Commands.Shared;


public sealed record CommandResult(bool Success, string Message)
{
    public static CommandResult Ok(string message) => new(true, message);
    public static CommandResult Fail(string message) => new(false, message);
}

public sealed record MoveResult(bool Moved, string? Message)
{
    public static MoveResult Success() => new(true, null);

    public static MoveResult Failed(string message) => new(false, message);
}

public sealed record ResetZoneResult(bool Success, string Message)
{
    public static ResetZoneResult Failed(string message) => new(false, message);

    public static ResetZoneResult Succeeded(string message) => new(true, message);
}

/// <param name="BroadcastMessage">An act() template, where $t is the <paramref name="Text"/></param>
/// <param name="Text">What they typed</param>
public sealed record SayResult(bool Success, string Message, string? BroadcastMessage, string? Text = null)
{
    public static SayResult Failed(string message) => new(false, message, null);

    public static SayResult Succeeded(string message, string broadcastMessage, string text) =>
        new(true, message, broadcastMessage, text);
}

public sealed record RoomView(
    string Name,
    string Description,
    IReadOnlyList<string> MobLines,
    IReadOnlyList<string> ObjectLines,
    IReadOnlyList<string> PlayerLines,
    string ExitLine);

/// <param name="Message">What the sender reads first, or null</param>
/// <param name="Notice">What the sender reads about the recipient after it, an act() template where $N is them, or null</param>
public sealed record TellResult(
    bool Success, string? Message, string? RecipientMessage, PlayerState? Recipient, bool IsHistoryRequest,
    string? Notice = null)
{
    public static TellResult Failed(string message) => new(false, message, null, null, false);

    /// <summary>It doesn't reach them, and why is about them.</summary>
    public static TellResult NotReached(PlayerState recipient, string notice) =>
        new(false, null, null, recipient, false, notice);

    public static TellResult Succeeded(
        string message, string recipientMessage, PlayerState recipient, string? notice) =>
        new(true, message, recipientMessage, recipient, false, notice);

    public static TellResult ShowHistory() => new(false, null, null, null, true);
}

/// <param name="Message">What the sender reads first, or null</param>
/// <param name="Notice">What the sender reads about the recipient after it, an act() template where $N is them, or null</param>
public sealed record ReplyResult(
    bool Success, string? Message, string? RecipientMessage, PlayerState? Recipient, string? Notice = null)
{
    public static ReplyResult Failed(string message) => new(false, message, null, null);

    /// <summary>It doesn't reach them, and why is about them.</summary>
    public static ReplyResult NotReached(PlayerState recipient, string notice) =>
        new(false, null, null, recipient, notice);

    public static ReplyResult Succeeded(string message, string recipientMessage, PlayerState recipient) =>
        new(true, message, recipientMessage, recipient);
}

/// <param name="BroadcastMessage">An act() template, where $t is the <paramref name="Text"/></param>
/// <param name="Text">What they typed</param>
public sealed record EmoteResult(bool Success, string Message, string? BroadcastMessage, string? Text = null)
{
    public static EmoteResult Failed(string message) => new(false, message, null);

    public static EmoteResult Succeeded(string message, string broadcastMessage, string text) =>
        new(true, message, broadcastMessage, text);
}

/// <param name="BroadcastMessage">An act() template, where $t is the <paramref name="Text"/></param>
/// <param name="Text">What they typed</param>
public sealed record GossipResult(
    bool Success, string Message, string? BroadcastMessage, bool IsHistoryRequest, string? Text = null)
{
    public static GossipResult Failed(string message) => new(false, message, null, false);

    public static GossipResult Succeeded(string message, string broadcastMessage, string text) =>
        new(true, message, broadcastMessage, false, text);

    public static GossipResult ShowHistory() => new(false, string.Empty, null, true);
}

/// <param name="BroadcastMessage">An act() template, where $t is the <paramref name="Text"/></param>
/// <param name="Text">What they typed</param>
public sealed record ShoutResult(
    bool Success, string Message, string? BroadcastMessage, bool IsHistoryRequest, string? Text = null)
{
    public static ShoutResult Failed(string message) => new(false, message, null, false);

    public static ShoutResult Succeeded(string message, string broadcastMessage, string text) =>
        new(true, message, broadcastMessage, false, text);
    
    public static ShoutResult ShowHistory() => new(false, string.Empty, null, true);
}
