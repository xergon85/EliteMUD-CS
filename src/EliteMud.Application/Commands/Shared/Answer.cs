using EliteMud.Game;

namespace EliteMud.Application.Commands.Shared;

/// <summary>
/// One sentence a command answers with, and what it is about. <see cref="ActMessenger.Reply"/> fills it in, so the names of
/// things and what was typed are never part of the text.
/// </summary>
/// <param name="Text">An act() template</param>
/// <param name="Thing">$p in it</param>
/// <param name="Other">$P in it, such as the bag the thing is in</param>
/// <param name="Typed">$t in it, shown as it is: what was typed, or another text such as an amount of coins</param>
/// <param name="RoomSees">What those in the room who see the actor read of the same things, or null for nothing</param>
public sealed record Answer(
    string Text, ObjectDefinition? Thing = null, ObjectDefinition? Other = null, string? Typed = null,
    string? RoomSees = null);

/// <summary>What came of moving things.</summary>
/// <param name="Success">Whether any was moved</param>
/// <param name="Answers">What was moved and what was refused, in order</param>
public sealed record MovedThings(bool Success, IReadOnlyList<Answer> Answers)
{
    public static MovedThings Refused(Answer why) => new(false, [why]);

    /// <summary>All of them after each other. Something was moved if it was in any.</summary>
    public static MovedThings All(IReadOnlyList<MovedThings> each) =>
        new(each.Any(one => one.Success), each.SelectMany(one => one.Answers).ToList());

    /// <summary>The same, with one more line at the end.</summary>
    public MovedThings Then(Answer last) => this with { Answers = [.. Answers, last] };
}
