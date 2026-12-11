using EliteMud.Application.Commands.Shared;
using EliteMud.Application.Spells;
using EliteMud.Game;

namespace EliteMud.Application.Commands;

/// <summary>
/// Cast a spell at someone (legacy do_cast, spell_parser.c:656): cast 'magic missile' guard, cast 'mag' guard or
/// cast 32 guard. Without a name, a harmful spell goes to whoever you're fighting and any other to yourself. The magic
/// itself is <see cref="SpellCasting"/>.
/// </summary>
[Command("cast", Aliases = new[] { "c", "ca" })]
public sealed class CastCommand(
    SpellRegistry spells, SpellMetadataRegistry spellNames, TargetFinder targets, Attacks attacks, SpellCasting casting)
    : ICommand
{
    public void Run(CommandContext context)
    {
        var actor = context.Actor;
        var typed = context.Argument.Trim();
        if (typed.Length == 0)
        {
            context.Reply("Cast which what where?");
            return;
        }

        if (Parse(typed) is not var (spellName, targetName))
        {
            context.Reply("Magic must always be enclosed by the holy magic symbols: '");
            return;
        }

        if (spellNames.Find(spellName) is not { } named)
        {
            context.Reply("Sim Sala Bim Bam Bom???");
            return;
        }

        if (!spells.TryGetSpell((SpellType)named.Id, out var spell) || spell == null)
        {
            context.Reply($"The spell '{named.Name}' is not implemented yet.");
            return;
        }

        if (SpellCasting.WhyNot(spell, actor) is { } why)
        {
            context.Reply(why);
            return;
        }

        if (FindTarget(context, spell, targetName) is not { } target)
        {
            return;
        }

        if (spell.IsHarmful)
        {
            attacks.Start(context, target, attack => casting.Harm(spell, attack));
        }
        else
        {
            context.Show(casting.Help(spell, actor, target).Messages);
        }
    }

    /// <summary>The spell, a name between quotes or a number, and what follows it. Null if a quote is missing.</summary>
    private static (string Spell, string Target)? Parse(string argument)
    {
        if (char.IsAsciiDigit(argument[0]))
        {
            var words = argument.Split(' ', 2, StringSplitOptions.TrimEntries);
            return (words[0], words.ElementAtOrDefault(1) ?? string.Empty);
        }

        var closingQuote = argument[0] == '\'' ? argument.IndexOf('\'', 1) : -1;
        return closingQuote < 0
            ? null
            : (argument[1..closingQuote], argument[(closingQuote + 1)..].Trim());
    }

    /// <summary>Whom the spell is for, or null after telling the actor why there is nobody.</summary>
    private ICombatant? FindTarget(CommandContext context, ISpellHandler spell, string name)
    {
        var actor = context.Actor;
        switch (spell.TargetType)
        {
            case SpellTargetType.Self:
                return actor;

            case SpellTargetType.SingleEnemy or SpellTargetType.SingleAlly when name.Length > 0:
                if (targets.Find(actor, name, Scope.Characters) is Target.Character(var named))
                {
                    return named;
                }

                context.Reply("Nobody here by that name.");
                return null;

            case SpellTargetType.SingleAlly:
                return actor;

            case SpellTargetType.SingleEnemy:
                if (actor.Fighting == null)
                {
                    context.Reply("Who should the spell be cast upon?");
                }

                return actor.Fighting;

            default:
                context.Reply("Area spells are not yet implemented.");
                return null;
        }
    }
}
