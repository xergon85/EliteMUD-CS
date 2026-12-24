using EliteMud.Application.Commands.Shared;
using EliteMud.Game;

namespace EliteMud.Application.Commands;

/// <summary>
/// The skills you know and how well, by number (legacy do_practice, act.other.c:476, SCMD_SKILLS).
/// </summary>
[Command("skills", Aliases = ["skill"], DuringWait = true)]
public sealed class SkillsCommand(SkillMetadataRegistry skills) : ICommand
{
    public void Run(CommandContext context)
    {
        if (PracticeList.AsksForTheClassList(context))
        {
            context.Reply(PracticeList.NoClassList);
            return;
        }

        var known = skills.PracticeEntries()
            .OrderBy(skill => skill.Id.Value)
            .Select(skill => (skill.Name, skill.Status, Percent: context.Actor.GetProficiency(skill.Id)))
            .Where(skill => skill.Percent > 0)
            .Select(skill => $"{PracticeList.AbilityName(skill.Name, skill.Status)} {PracticeList.HowGood(skill.Percent, 14)}")
            .ToList();

        PracticeList.Show(context, "These are the skills you know:", known);
    }
}
