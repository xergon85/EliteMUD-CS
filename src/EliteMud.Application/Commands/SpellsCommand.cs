using EliteMud.Application.Commands.Shared;
using EliteMud.Game;

namespace EliteMud.Application.Commands;

/// <summary>
/// The spells you know and how well, by number (legacy do_practice, act.other.c:476, SCMD_SPELLS).
/// </summary>
[Command("spells", DuringWait = true)]
public sealed class SpellsCommand(SpellMetadataRegistry spells) : ICommand
{
    public void Run(CommandContext context)
    {
        if (PracticeList.AsksForTheClassList(context))
        {
            context.Reply(PracticeList.NoClassList);
            return;
        }

        var known = spells.PracticeEntries()
            .OrderBy(spell => spell.Id.Value)
            .Select(spell => (spell.Id, spell.Name, spell.Status, Percent: context.Actor.GetProficiency(spell.Id)))
            .Where(spell => spell.Percent > 0)
            .Select(spell => $"#y{spell.Id.Value,3} {PracticeList.AbilityName(spell.Name, spell.Status)} {PracticeList.HowGood(spell.Percent, 12)}")
            .ToList();

        PracticeList.Show(context, "These are the spells you know:", known);
    }
}
