using System.Globalization;
using EliteMud.Application.Commands.Shared;
using EliteMud.Application.Progression;
using EliteMud.Game;

namespace EliteMud.Application.Commands;

/// <summary>
/// An administrator sets how well a player in the game knows a skill or a spell: skillset thor "second attack" 75.
/// Only the administrator is told. Legacy: do_skillset, modify.c, which also takes the start of a name, clamps the
/// number and edits offline characters; this refuses all three (docs/intents/40-skillset.md).
/// </summary>
[Command("skillset", Admin = true)]
public sealed class SkillsetCommand(AbilityLookup abilities, ProficiencyGrants grants) : ICommand
{
    public void Run(CommandContext context)
    {
        if (Parse(context.Argument.Trim()) is not (var player, var typed, var written))
        {
            context.Reply("Usage: skillset <online-player|me> <ability> <proficiency>");
            context.Reply("The ability is a skill's or spell's full name, slug or number. Put a name of several words " +
                          "in quotes: skillset me \"second attack\" 75. Write a quote inside them twice.");
            return;
        }

        if (abilities.Find(typed) is not { } ability)
        {
            context.Reply($"There is no skill or spell '{typed}'. Use its full name, slug or number, and quotes " +
                          "around a name of several words.");
            return;
        }

        // Digits only: no sign, fraction or exponent
        if (!byte.TryParse(written, NumberStyles.None, CultureInfo.InvariantCulture, out var proficiency)
            || proficiency > 100)
        {
            context.Reply("Proficiency must be a whole number from 0 to 100.");
            return;
        }

        // A character's name has at least three letters, so nobody is called Me
        var name = player.Equals("me", StringComparison.OrdinalIgnoreCase) ? context.Actor.Name : player;
        if (grants.Set(name, ability, proficiency, context.Actor) is not { } grant)
        {
            context.Reply($"No player called '{player}' is in the game.");
            return;
        }

        context.Reply($"You set {grant.Player}'s {ability.Name} to {grant.After}% (was {grant.Before}%).");
        if (ability.Status != AbilityStatus.Active)
        {
            var status = ability.Status == AbilityStatus.Planned ? "planned" : "disabled";
            context.Reply($"Warning: {ability.Name} is {status}, so nobody can use it for now.");
        }
    }

    /// <summary>
    /// The player, the ability, between quotes or one word, and what follows it. Null if one of the three is missing. A
    /// quote first means that the player is: no name starts with one.
    /// </summary>
    private static (string Player, string Ability, string Proficiency)? Parse(string argument)
    {
        var (player, rest) = FirstWord(argument);
        if (rest.Length == 0 || IsQuote(player[0]))
        {
            return null;
        }

        var parsed = IsQuote(rest[0]) ? Quoted(rest) : FirstWord(rest);
        return parsed is var (ability, proficiency) && proficiency.Length > 0 ? (player, ability, proficiency) : null;
    }

    private static bool IsQuote(char character) => character is '"' or '\'';

    /// <summary>
    /// What stands between the quotes the text starts with, and what follows them. The same quote written twice is one
    /// in the name: "Dragon's ""Breath""". Null if the quotes don't end, or something is written right after them.
    /// </summary>
    private static (string Name, string Remainder)? Quoted(string text)
    {
        var quote = text[0];
        var end = text.IndexOf(quote, 1);
        while (end >= 0 && end + 1 < text.Length && text[end + 1] == quote)
        {
            end = text.IndexOf(quote, end + 2);
        }

        if (end < 0 || end + 1 < text.Length && !char.IsWhiteSpace(text[end + 1]))
        {
            return null;
        }

        return (text[1..end].Replace($"{quote}{quote}", $"{quote}"), text[(end + 1)..].Trim());
    }

    private static (string Word, string Remainder) FirstWord(string text)
    {
        var parts = text.Split((char[]?)null, 2, StringSplitOptions.TrimEntries);
        return (parts[0], parts.ElementAtOrDefault(1) ?? string.Empty);
    }
}
