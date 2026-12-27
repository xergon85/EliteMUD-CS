using EliteMud.Application.Skills;
using EliteMud.Application.World;
using EliteMud.Game;
using Microsoft.Extensions.Logging;

namespace EliteMud.Application.Combat;

/// <summary>Shows what someone did to whoever is meant to see it, wherever they all are at that moment.</summary>
public delegate Task ShowMessages(IEnumerable<SkillMessage> messages, ICombatant actor);

/// <summary>
/// One round of every fight (legacy perform_violence(), fight.c:1665): the players' attacks, then the mobs'. Each swing
/// is a new <see cref="Attack"/>, so a rule also counts in a fight that is already going on.
/// </summary>
public sealed class CombatRound(
    IWorldState world,
    AttackRules rules,
    AttackTurn attackTurn,
    CombatCalculator combatCalculator,
    SkillRegistry skills,
    ILogger<CombatRound> log)
{
    private static readonly (SkillId Skill, int Difficulty, bool NeedsOffHand)[] ExtraAttacks =
    [
        (new SkillId(304), 120, false),
        (new SkillId(326), 140, false),
        (new SkillId(327), 160, false),
        (new SkillId(317), 160, true)
    ];

    internal static IEnumerable<SkillId> ImplementedSkills => ExtraAttacks.Select(attack => attack.Skill);

    private static int MaxAttacks => 1 + ExtraAttacks.Length;

    /// <param name="show">
    /// Called after each thing that happens and not at the end, since a later hit can move someone to another room
    /// </param>
    public async Task RunAsync(ShowMessages show)
    {
        // Before anyone attacks, so that a wait of two rounds from this one is over in the next but one
        var players = world.Population.Players.ToList();
        foreach (var body in players.Concat<ICombatant>(Mobs()))
        {
            body.DecrementWaitState();
        }

        foreach (var player in players.Where(player => player.Fighting != null).ToList())
        {
            try
            {
                await PlayerTurnAsync(player, show);
            }
            catch (Exception ex)
            {
                log.LogError(ex, "[Combat] Error processing combat for {Player}", player.Name);
            }
        }

        // Mob against mob doesn't attack yet
        var fightingMobs = Mobs().Where(mob => mob.Fighting is PlayerState).ToList();
        foreach (var mob in fightingMobs)
        {
            try
            {
                await MobTurnAsync(mob, show);
            }
            catch (Exception ex)
            {
                log.LogError(ex, "[Combat] Error processing the attack of {Mob}", mob.Name);
            }
        }
    }

    private IEnumerable<MobInstance> Mobs() =>
        world.World.Rooms.Keys.SelectMany(roomId => world.Population.MobsIn(roomId));

    /// <summary>
    /// The first attack always happens, the second to fourth take a skill, and the fifth is the off hand's.
    /// </summary>
    private async Task PlayerTurnAsync(PlayerState player, ShowMessages show)
    {
        // A player knocked down in a fight gets up instead of their first attack (legacy perform_violence,
        // fight.c:1701); the extra attacks still roll
        var firstAttack = 1;
        if (player.Position == Position.Sitting)
        {
            player.Position = Position.Fighting;
            await show(
                [
                    new SkillMessage(SkillMessageTarget.Actor, "You regain your senses and scramble to your feet."),
                    new SkillMessage(SkillMessageTarget.Others, "$n scrambles to $s feet!")
                ],
                player);
            firstAttack = 2;
        }
        else if (player.Position < Position.Fighting)
        {
            // Can't fight (resting, sleeping, stunned or worse), but can still be attacked
            return;
        }

        for (var attackNumber = firstAttack; attackNumber <= MaxAttacks; attackNumber++)
        {
            if (player.Fighting is not { } opponent)
            {
                return; // the fight ended, e.g. the opponent died or fled
            }

            if (attackNumber > 1 && !CanPerformExtraAttack(player, attackNumber))
            {
                continue;
            }

            // A mob that died or left is in another room or nowhere
            if (opponent.RoomId != player.RoomId)
            {
                CombatCalculator.StopFighting(player);
                await show([new SkillMessage(SkillMessageTarget.Actor, "Your opponent has left.")], player);
                return;
            }

            await SwingAsync(player, opponent, show, offHand: attackNumber == MaxAttacks);
        }
    }

    /// <summary>
    /// A mob attacks once, whether or not the player can fight back. One not yet in the fighting position gets into it
    /// instead.
    /// </summary>
    private async Task MobTurnAsync(MobInstance mob, ShowMessages show)
    {
        if (mob.Fighting is not { } opponent)
        {
            return; // the fight ended earlier this round, e.g. the player fled
        }

        if (opponent.RoomId != mob.RoomId)
        {
            // Player left or disconnected
            CombatCalculator.StopFighting(mob);
            return;
        }

        // A mob joins a fight in whatever position it was in (legacy set_fighting); it spends its turn getting into the
        // fighting position, scrambling up if it was down (legacy perform_violence, fight.c:1690)
        if (mob.Position != Position.Fighting)
        {
            if (mob.Position < Position.Standing)
            {
                await show([new SkillMessage(SkillMessageTarget.Others, "$n scrambles to $s feet!")], mob);
            }

            mob.Position = Position.Fighting;
            return;
        }

        await SwingAsync(mob, opponent, show);
    }

    private async Task SwingAsync(ICombatant attacker, ICombatant victim, ShowMessages show, bool offHand = false)
    {
        switch (Attack.Start(attacker, victim, rules))
        {
            case AttackAttempt.Allowed(var attack):
                await show(attackTurn.Take(attack, offHand).Messages, attacker);
                break;

            // The fight is over for both, and each is told once. Deliberately not legacy, where damage() (fight.c:800)
            // repeats the reason at every swing and the fight goes on without damage.
            case AttackAttempt.Refused(var why):
                CombatCalculator.StopFighting(attacker);
                if (victim.Fighting == attacker)
                {
                    CombatCalculator.StopFighting(victim);
                }

                await show(
                    [
                        new SkillMessage(SkillMessageTarget.Actor, why),
                        new SkillMessage(SkillMessageTarget.Victim, "$n stops fighting you.", victim)
                    ],
                    attacker);
                break;
        }
    }

    /// <summary>
    /// Whether a player gets an attack beyond the first (legacy perform_violence): number(1, difficulty) &lt; skill. The
    /// fifth also takes something in the off hand.
    /// </summary>
    private bool CanPerformExtraAttack(PlayerState player, int attackNumber)
    {
        var (skill, difficulty, needsOffHand) = ExtraAttacks[attackNumber - 2];
        if (!skills.IsAvailable(skill))
        {
            return false;
        }

        if (needsOffHand && !player.Equipment.ContainsKey(EquipmentSlot.Hold))
        {
            return false;
        }

        var skillPercent = player.GetProficiency(skill);
        return skillPercent > 0 && combatCalculator.RollDice(1, difficulty) < skillPercent;
    }
}
