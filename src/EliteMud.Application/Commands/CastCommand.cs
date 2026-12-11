using EliteMud.Application.Commands.Shared;
using EliteMud.Application.Spells;
using EliteMud.Game;

namespace EliteMud.Application.Commands;

/// <summary>
/// Cast a spell at someone (legacy do_cast, spell_parser.c:656): cast 'magic missile' guard, cast mm guard or
/// cast 1 guard. Without a name, a harmful spell goes to whoever you're fighting and any other to yourself. The magic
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
        var (spellName, targetName) = Parse(context.Argument.Trim());
        if (spellName.Length == 0)
        {
            context.Reply("Cast which spell? (usage: cast 'spell name' or cast #id)");
            return;
        }

        var known = int.TryParse(spellName, out var id)
            ? spellNames.GetById(id)
            : spellNames.GetByNameOrAlias(spellName);
        if (known == null)
        {
            context.Reply($"You don't know a spell called '{spellName}'.");
            return;
        }

        if (!spells.TryGetSpell((SpellType)known.Id, out var spell) || spell == null)
        {
            context.Reply($"The spell '{known.Name}' is not implemented yet.");
            return;
        }

        if (!spell.CanCast(actor))
        {
            context.Reply(spell.GetCannotCastMessage(actor));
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

    /// <summary>The spell, between quotes or a single word, and what follows it. Empty if it isn't there.</summary>
    private static (string Spell, string Target) Parse(string argument)
    {
        if (!argument.StartsWith('\''))
        {
            var words = argument.Split(' ', 2, StringSplitOptions.TrimEntries);
            return (words[0], words.ElementAtOrDefault(1) ?? string.Empty);
        }

        var closingQuote = argument.IndexOf('\'', 1);
        return closingQuote < 0
            ? (string.Empty, string.Empty)
            : (argument[1..closingQuote].Trim(), argument[(closingQuote + 1)..].Trim());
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

                context.Reply($"You don't see '{name}' here.");
                return null;

            case SpellTargetType.SingleAlly:
                return actor;

            case SpellTargetType.SingleEnemy:
                if (actor.Fighting == null)
                {
                    context.Reply("Cast this spell on whom?");
                }

                return actor.Fighting;

            default:
                context.Reply("Area spells are not yet implemented.");
                return null;
        }
    }
}
