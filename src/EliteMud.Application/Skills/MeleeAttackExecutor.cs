using EliteMud.Application.Ai;
using EliteMud.Application.Combat;
using EliteMud.Application.World;
using EliteMud.Game;

namespace EliteMud.Application.Skills;

/// <summary>
/// Starting a fight with a first attack (legacy do_hit, act.offensive.c:152), the same as in the rounds that follow
/// (<see cref="AttackTurn"/>). Not a skill: anyone can. It doesn't know how the victim was chosen; a player does that with
/// <see cref="EliteMud.Application.Commands.KillCommand"/>.
/// </summary>
public sealed class MeleeAttackExecutor(IWorldState worldState, MobAiService mobAi, AttackTurn attackTurn)
{
    public SkillResult Execute(Attack attack)
    {
        var attacker = attack.Attacker;
        var victim = attack.Victim;

        if (attacker.Position < Position.Fighting)
        {
            return SkillResult.Failed("You can't attack while sitting down!");
        }

        // In a fight the combat rounds do the hitting
        if (attacker.Fighting != null)
        {
            return SkillResult.Failed("You do the best you can!");
        }

        // Out of movement, there's no attack at all, so no fight starts either (legacy hit())
        SkillResult hit;
        try
        {
            hit = attackTurn.Take(attack);
        }
        finally
        {
            // After the attack, so that it doesn't stop a trigger in it, and whatever came of it
            attacker.Wait(CombatConstants.WaitStates.Kill);
        }

        if (!hit.Success)
        {
            return hit;
        }

        // Other mobs help the one attacked, after the hit (legacy autoassist(), fight.c:1725); a mob that just died has
        // no fight left to join
        if (victim is MobInstance mob)
        {
            mobAi.ProcessAssist(mob, attacker.RoomId, worldState);
        }

        return SkillResult.Succeeded(
        [
            .. attack.Messages(
                toAttacker: "You attack $N!",
                toVictim: "$n attacks you!",
                toOthers: "$n attacks $N!"),
            .. hit.Messages
        ]);
    }
}
