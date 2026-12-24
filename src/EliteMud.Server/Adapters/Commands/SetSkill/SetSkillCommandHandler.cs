using EliteMud.Application.Commands.Shared;
using EliteMud.Application.Skills;
using EliteMud.Game;
using EliteMud.Server.Adapters.Commands.Shared;

namespace EliteMud.Server.Adapters.Commands.SetSkill;

[Command("setskill", Admin = true)]
internal sealed class SetSkillCommandHandler : ICommandHandler
{
    private readonly SkillRegistry _skills;

    public SetSkillCommandHandler(SkillRegistry skills)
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
            var ordinary = new[]
            {
                (new SkillId(323), "kick"), (new SkillId(324), "bash"), (new SkillId(315), "backstab (bs)"),
                (new SkillId(318), "dodge"), (new SkillId(328), "parry"), (new SkillId(338), "tumble"),
                (new SkillId(325), "rescue")
            }.Where(skill => _skills.IsAvailable(skill.Item1)).Select(skill => skill.Item2);
            var multiAttack = new[]
            {
                (new SkillId(304), "2ndattack"), (new SkillId(326), "3rdattack"),
                (new SkillId(327), "4thattack"), (new SkillId(317), "dualwield")
            }.Where(skill => _skills.IsAvailable(skill.Item1)).Select(skill => skill.Item2);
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
        if (!TryParseSkill(skillName, out var skillId))
        {
            await context.Session.SendLineAsync($"Unknown skill: {skillName}", cancellationToken);
            await context.Session.SendLineAsync("Use setskill without arguments to see available skills.", cancellationToken);
            return CommandOutcome.Continue;
        }

        if (!_skills.IsAvailable(skillId))
        {
            await context.Session.SendLineAsync($"The {skillName} skill isn't available right now.", cancellationToken);
            return CommandOutcome.Continue;
        }

        if (!byte.TryParse(parts[1], out var proficiency) || proficiency > 100)
        {
            await context.Session.SendLineAsync("Proficiency must be a number between 0 and 100.", cancellationToken);
            return CommandOutcome.Continue;
        }

        context.Player.SetProficiency(skillId, proficiency);
        await context.Session.SendLineAsync($"You set your {skillName} skill to {proficiency}%.", cancellationToken);
        return CommandOutcome.Continue;
    }

    private static bool TryParseSkill(string skillName, out SkillId skillId)
    {
        return skillName switch
        {
            "kick" => Set(out skillId, new SkillId(323)),
            "bash" => Set(out skillId, new SkillId(324)),
            "backstab" or "bs" => Set(out skillId, new SkillId(315)),
            "rescue" => Set(out skillId, new SkillId(325)),
            "dodge" => Set(out skillId, new SkillId(318)),
            "parry" => Set(out skillId, new SkillId(328)),
            "tumble" => Set(out skillId, new SkillId(338)),
            "2ndattack" or "2nd" => Set(out skillId, new SkillId(304)),
            "3rdattack" or "3rd" => Set(out skillId, new SkillId(326)),
            "4thattack" or "4th" => Set(out skillId, new SkillId(327)),
            "dualwield" or "dual" => Set(out skillId, new SkillId(317)),
            _ => Unset(out skillId)
        };

        static bool Set(out SkillId skill, SkillId value)
        {
            skill = value;
            return true;
        }

        static bool Unset(out SkillId skill)
        {
            skill = default;
            return false;
        }
    }
}
