using EliteMud.Application.Commands.Shared;
using EliteMud.Game;
using EliteMud.Server.Adapters.Commands.Shared;

namespace EliteMud.Server.Adapters.Commands.SetSkill;

[Command("setskill", Admin = true)]
internal sealed class SetSkillCommandHandler : ICommandHandler
{
    private readonly SkillMetadataRegistry _skills;

    public SetSkillCommandHandler(SkillMetadataRegistry skills)
    {
        _skills = skills;
    }
    public async ValueTask<CommandOutcome> HandleAsync(
        CommandRequest command,
        ConnectionContext context,
        CancellationToken cancellationToken)
    {
        // POC: Testing command - available to all players for validation
        // In production, this would require level 35+ (immortal/god level)
        // TODO: Re-enable level check after POC testing complete

        if (string.IsNullOrWhiteSpace(command.Argument))
        {
            await context.Session.SendLineAsync("Usage: setskill <skill> <proficiency>", cancellationToken);
            var available = _skills.GetAll().Select(skill => (skill.Id, skill.Name)).ToDictionary(skill => skill.Id, skill => skill.Name);
            var ordinary = new[]
            {
                (SkillType.Kick, "kick"), (SkillType.Bash, "bash"), (SkillType.Backstab, "backstab (bs)"),
                (SkillType.Dodge, "dodge"), (SkillType.Parry, "parry"), (SkillType.Tumble, "tumble"),
                (SkillType.Rescue, "rescue")
            }.Where(skill => available.ContainsKey((int)skill.Item1)).Select(skill => skill.Item2);
            var multiAttack = new[]
            {
                (SkillType.SecondAttack, "2ndattack"), (SkillType.ThirdAttack, "3rdattack"),
                (SkillType.FourthAttack, "4thattack"), (SkillType.DualWield, "dualwield")
            }.Where(skill => available.ContainsKey((int)skill.Item1)).Select(skill => skill.Item2);
            await context.Session.SendLineAsync($"Available skills: {string.Join(", ", ordinary)}", cancellationToken);
            await context.Session.SendLineAsync($"Multi-attack: {string.Join(", ", multiAttack)}", cancellationToken);
            await context.Session.SendLineAsync("Proficiency: 0-100", cancellationToken);
            return CommandOutcome.Continue;
        }

        var parts = command.Argument.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        if (parts.Length != 2)
        {
            await context.Session.SendLineAsync("Usage: setskill <skill> <proficiency>", cancellationToken);
            return CommandOutcome.Continue;
        }

        var skillName = parts[0].ToLowerInvariant();
        if (!TryParseSkill(skillName, out var skillType))
        {
            await context.Session.SendLineAsync($"Unknown skill: {skillName}", cancellationToken);
            await context.Session.SendLineAsync("Use setskill without arguments to see available skills.", cancellationToken);
            return CommandOutcome.Continue;
        }

        if (!_skills.HasSkill(skillType))
        {
            await context.Session.SendLineAsync($"The {skillName} skill isn't available right now.", cancellationToken);
            return CommandOutcome.Continue;
        }

        if (!byte.TryParse(parts[1], out var proficiency) || proficiency > 100)
        {
            await context.Session.SendLineAsync("Proficiency must be a number between 0 and 100.", cancellationToken);
            return CommandOutcome.Continue;
        }

        context.Player.SetSkill(skillType, proficiency);
        await context.Session.SendLineAsync($"You set your {skillName} skill to {proficiency}%.", cancellationToken);
        return CommandOutcome.Continue;
    }

    private static bool TryParseSkill(string skillName, out SkillType skillType)
    {
        return skillName switch
        {
            "kick" => Set(out skillType, SkillType.Kick),
            "bash" => Set(out skillType, SkillType.Bash),
            "backstab" or "bs" => Set(out skillType, SkillType.Backstab),
            "rescue" => Set(out skillType, SkillType.Rescue),
            "dodge" => Set(out skillType, SkillType.Dodge),
            "parry" => Set(out skillType, SkillType.Parry),
            "tumble" => Set(out skillType, SkillType.Tumble),
            "2ndattack" or "2nd" => Set(out skillType, SkillType.SecondAttack),
            "3rdattack" or "3rd" => Set(out skillType, SkillType.ThirdAttack),
            "4thattack" or "4th" => Set(out skillType, SkillType.FourthAttack),
            "dualwield" or "dual" => Set(out skillType, SkillType.DualWield),
            _ => Unset(out skillType)
        };

        static bool Set(out SkillType skill, SkillType value)
        {
            skill = value;
            return true;
        }

        static bool Unset(out SkillType skill)
        {
            skill = default;
            return false;
        }
    }
}
