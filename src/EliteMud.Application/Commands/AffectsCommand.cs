using EliteMud.Application.Commands.Shared;
using EliteMud.Application.Stats;
using EliteMud.Game;
using System.Text;

namespace EliteMud.Application.Commands;

/// <summary>
/// Shows the spells on the character: what they change and how long they last.
/// </summary>
[Command("affects", Aliases = ["aff"], DuringWait = true)]
public sealed class AffectsCommand : ICommand
{
    public void Run(CommandContext context)
    {
        var affects = context.Actor.Affects;

        if (affects.Count == 0)
        {
            context.Reply("You are not affected by any spells.");
            return;
        }

        var output = new StringBuilder();
        output.AppendLine("#GAffects:#N");
        output.AppendLine();

        // One entry per bonus, as each used to be an affect of its own; an affect with none has one entry
        foreach (var affect in affects)
        {
            foreach (var modifier in affect.Modifiers.DefaultIfEmpty())
            {
                // Format: "Spell: Armor"
                output.AppendLine($"#CSpell:#N {affect.Name}");

                // Format: "  Modifies: Armor Class by -20"
                if (modifier is { Amount: not 0 } bonus)
                {
                    var modifierText = bonus.Amount > 0 ? $"+{bonus.Amount}" : $"{bonus.Amount}";
                    output.AppendLine($"  #YModifies:#N {StatName(bonus)} by {modifierText}");
                }

                // Format: "  Duration: 24 hours"
                var hoursText = affect.DurationHours == 1 ? "hour" : "hours";
                output.AppendLine($"  #BDuration:#N {affect.DurationHours} {hoursText}");

                output.AppendLine();
            }
        }

        context.Reply(output.ToString().TrimEnd());
    }

    /// <summary>The name of the stat a bonus changes; its key for a stat with no name here.</summary>
    private static string StatName(IStatModifier modifier) =>
        StatCatalog.All.FirstOrDefault(stat => stat.Makes(modifier)) is { } stat
            ? StatNames.GetValueOrDefault(stat.Stat, stat.Key)
            : "None";

    private static readonly Dictionary<Type, string> StatNames = new()
    {
        [typeof(Strength)] = "Strength",
        [typeof(Dexterity)] = "Dexterity",
        [typeof(Intelligence)] = "Intelligence",
        [typeof(Wisdom)] = "Wisdom",
        [typeof(Constitution)] = "Constitution",
        [typeof(Charisma)] = "Charisma",
        [typeof(MaxHit)] = "Max Hit Points",
        [typeof(MaxMana)] = "Max Mana",
        [typeof(MaxMovement)] = "Max Movement",
        [typeof(ArmorClass)] = "Armor Class",
        [typeof(Hitroll)] = "Hit Roll",
        [typeof(Damroll)] = "Damage Roll",
        [typeof(SavingPhysical)] = "Saving Throw vs Physical",
        [typeof(SavingMental)] = "Saving Throw vs Mental",
        [typeof(SavingMagic)] = "Saving Throw vs Magic",
        [typeof(SavingPoison)] = "Saving Throw vs Poison",
        [typeof(MagicResistance)] = "Magic Resistance"
    };
}
