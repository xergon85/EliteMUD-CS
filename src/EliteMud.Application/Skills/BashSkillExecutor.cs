using EliteMud.Application.Combat;
using EliteMud.Application.World;
using EliteMud.Game;

namespace EliteMud.Application.Skills;

/// <summary>
/// Attacking someone with your shield: they end up on the ground, or you do (legacy do_bash,
/// act.offensive.c:548-582). It doesn't know how the victim was chosen; a player does that with
/// <see cref="EliteMud.Application.Commands.BashCommand"/>.
/// </summary>
public sealed class BashSkillExecutor
{
    private readonly BashSkill _bashSkill;
    private readonly CombatDamage _combatDamage;
    private readonly IWorldState _worldState;

    public BashSkillExecutor(SkillRegistry skillRegistry, CombatDamage combatDamage, IWorldState worldState)
    {
        _bashSkill = (BashSkill)skillRegistry.GetActiveSkill(SkillType.Bash);
        _combatDamage = combatDamage;
        _worldState = worldState;
    }

    /// <summary>
    /// Why this character can't bash at all right now, or null if they can. Lacking the skill is no reason: legacy
    /// lets anyone try, and fail.
    /// </summary>
    public string? WhyNot(ICombatant attacker)
    {
        // Legacy checks the position before any command (interpreter.c:935)
        switch (attacker.Position)
        {
            case Position.Dead:
                return "Lie still; you are DEAD!!! :-(";
            case Position.MortallyWounded or Position.Incapacitated:
                return "You are in a pretty bad shape, unable to do anything!";
            case Position.Stunned:
                return "All you can do right now is think about the stars!";
            case Position.Sleeping:
                return "In your dreams, or what?";
            case Position.Resting:
                return "Nah... You feel too relaxed to do that..";
            case Position.Sitting:
                return "Maybe you should get on your feet first?";
        }

        if (!attacker.Equipment.ContainsKey(EquipmentSlot.Shield))
        {
            return "You need to have a shield, to bash something.";
        }

        return _bashSkill.CanUse(attacker) ? null : _bashSkill.GetCannotUseMessage(attacker);
    }

    /// <summary>
    /// Rolls hit and knocks someone down; the shared damage path handles combat, death and experience.
    /// </summary>
    public SkillResult Execute(ICombatant attacker, ICombatant victim)
    {
        if ((WhyNot(attacker) ?? WhyNotThem(attacker, victim)) is { } reason)
        {
            return SkillResult.Failed(reason);
        }

        // Roll hit/miss
        var hit = _bashSkill.RollHit(attacker);
        if (!hit)
        {
            // Legacy: damage(ch, victim, 0, SKILL_BASH), then the attacker falls down
            var miss = _combatDamage.Apply(attacker, victim, 0); // a miss can still make them wimp out or bleed
            attacker.Position = Position.Sitting;

            // Attacker gets 2 rounds WAIT_STATE
            attacker.Wait(CombatConstants.WaitStates.Bash);

            return SkillResult.Succeeded(new[]
            {
                new SkillMessage(SkillMessageTarget.Actor, "You try to bash $N but kiss the ground instead.", victim),
                new SkillMessage(SkillMessageTarget.Victim, "$n tries to bash you but fails.", victim),
                new SkillMessage(SkillMessageTarget.Others, "$n tries to bash $N but ends up eating dirt.", victim)
            }.Concat(miss.Messages).ToArray());
        }

        // Success: victim falls down (and loses a round) before the damage, as legacy
        victim.Position = Position.Sitting;
        victim.Wait(CombatConstants.PULSE_VIOLENCE);

        var outcome = _combatDamage.Apply(
            attacker,
            victim,
            _bashSkill.CalculateDamage());

        var messages = new List<SkillMessage>
        {
            new(SkillMessageTarget.Actor, $"You easily bash $N. [{outcome.Damage}]", victim),
            new(SkillMessageTarget.Victim, $"$n easily bashes you! [{outcome.Damage}]", victim),
            new(SkillMessageTarget.Others, "$n easily bashes $N.", victim)
        };
        messages.AddRange(outcome.Messages);

        // Improve skill on successful hit
        if (attacker.TryImproveSkill(SkillType.Bash))
        {
            messages.Add(new SkillMessage(SkillMessageTarget.Actor, "Your skill - bash - just improved!"));
        }

        // Apply combat lag (WAIT_STATE) - bash takes 2 rounds
        attacker.Wait(CombatConstants.WaitStates.Bash);

        return new SkillResult(Success: true, Messages: messages.ToArray());
    }

    /// <summary>Yourself, someone who is gone, or someone you may not hurt here (legacy pkok_check, act.offensive.c:90).</summary>
    private string? WhyNotThem(ICombatant attacker, ICombatant victim)
    {
        if (attacker == victim)
        {
            return "Aren't we funny today...";
        }

        // An opponent who walks off is still your opponent until the next combat round. Legacy do_bash doesn't check, and
        // would hit them in their new room
        if (!_worldState.Population.CharactersIn(attacker.RoomId).Contains(victim))
        {
            return "They aren't here.";
        }

        var room = _worldState.World.GetRoom(attacker.RoomId);
        if (room.Flags.HasFlag(RoomFlags.Lawful))
        {
            return "No.  You can't bring yourself to hurt someone here, in this place.";
        }

        // Players can't sign up for player killing yet (legacy PLR_PKOK), so it takes a room for it, or a fight that
        // has already started
        var betweenPlayers = attacker is not MobInstance && victim is not MobInstance;
        return betweenPlayers && !room.Flags.HasFlag(RoomFlags.PkOk)
                              && attacker.Fighting != victim && victim.Fighting != attacker
            ? "Player killing is not allowed."
            : null;
    }
}
