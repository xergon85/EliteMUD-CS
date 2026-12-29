using EliteMud.Application.Characters;
using EliteMud.Application.Skills;
using EliteMud.Application.World;
using EliteMud.Game;
using Microsoft.Extensions.Logging;

namespace EliteMud.Application.Combat;

/// <summary>Shows what someone did to whoever is meant to see it, wherever they all are at that moment.</summary>
public delegate Task ShowMessages(IEnumerable<SkillMessage> messages, ICombatant actor);

/// <summary>
/// One round of every fight, in passes (<see cref="AttackPass"/>). In each, everyone in a fight gets a turn, whoever
/// joined last first, by the same rule for every body, and after it their friends may join (<see cref="Helpers"/>). Each
/// swing is a new <see cref="Attack"/>, so a rule also counts in a fight that is already going on. Legacy:
/// perform_violence(), fight.c:1665
/// </summary>
public sealed class CombatRound(
    IWorldState world,
    AttackRules rules,
    Sight sight,
    TriggerOrBlow triggerOrBlow,
    Helpers helpers,
    CombatCalculator combatCalculator,
    SkillRegistry skills,
    ILogger<CombatRound> log)
{
    /// <param name="show">
    /// Called after each thing that happens and not at the end, since a later hit can move someone to another room
    /// </param>
    public async Task RunAsync(ShowMessages show)
    {
        // Listed once a round, since going through every room is slow in a large world. Nobody enters it during a round,
        // and whoever leaves it has no opponent any more
        var everyone = world.Population.Players.Concat<ICombatant>(world.Population.Mobs).ToList();

        // Before anyone attacks, so that a wait of two rounds from this one is over in the next but one
        foreach (var body in everyone)
        {
            body.DecrementWaitState();
        }

        foreach (var pass in AttackPass.InOrder)
        {
            foreach (var (body, joined) in Fighting(everyone))
            {
                // Whoever joins a fight during the pass, or leaves one and joins another, has their turn in the next
                if (body.JoinedFight != joined)
                {
                    continue;
                }

                try
                {
                    if (await TakeTurnAsync(body, pass, show))
                    {
                        await helpers.JoinAsync(body, show);
                    }
                }
                catch (Exception ex)
                {
                    log.LogError(ex, "[Combat] Error processing combat for {Fighter}", body.Name);
                }
            }
        }
    }

    /// <summary>Those who have an opponent now, whoever joined last first, and when each joined.</summary>
    private static List<(ICombatant Body, long Joined)> Fighting(List<ICombatant> everyone) =>
        everyone
            .Where(body => body.Fighting is not null)
            .Select(body => (Body: body, Joined: body.JoinedFight))
            .OrderByDescending(fighter => fighter.Joined)
            .ToList();

    /// <summary>
    /// What a body does in one pass: nothing if someone has knocked it senseless, gets into the fighting position if it
    /// isn't, and otherwise attacks if the pass gives it an attack.
    /// </summary>
    /// <returns>Whether it could have attacked, also when the pass gave it no attack</returns>
    private async Task<bool> TakeTurnAsync(ICombatant body, AttackPass pass, ShowMessages show)
    {
        if (body.Fighting is not { } opponent)
        {
            return false; // the fight ended earlier in the pass, e.g. the opponent died or fled
        }

        // A mob that died or left is in another room or nowhere
        if (opponent.RoomId != body.RoomId)
        {
            CombatCalculator.StopFighting(body);
            await show([new SkillMessage(SkillMessageTarget.Actor, "Your opponent has left.")], body);
            return false;
        }

        if (body.TakeLostPass())
        {
            return false;
        }

        if (body.Position != Position.Fighting)
        {
            await GetIntoPositionAsync(body, show);
            return false;
        }

        if (pass.IsGivenTo(body, skills, combatCalculator))
        {
            await SwingAsync(body, opponent, show, pass.OffHand);
        }

        return true;
    }

    /// <summary>
    /// It costs the pass, whether or not it would have given an attack (legacy perform_violence, fight.c:1690-1706).
    /// Silent for someone standing; anyone who was down is seen getting up. Whoever their hit points keep down stays there.
    /// </summary>
    private static async Task GetIntoPositionAsync(ICombatant body, ShowMessages show)
    {
        if (!HitPointRules.CanGetUp(body))
        {
            return;
        }

        var wasDown = body.Position < Position.Fighting;
        body.Position = Position.Fighting;
        if (wasDown)
        {
            await show(
                [
                    new SkillMessage(SkillMessageTarget.Actor, "You regain your senses and scramble to your feet."),
                    new SkillMessage(SkillMessageTarget.Others, "$n scrambles to $s feet!", OnlySeen: true)
                ],
                body);
        }
    }

    private async Task SwingAsync(ICombatant attacker, ICombatant victim, ShowMessages show, bool offHand)
    {
        switch (Attack.Start(attacker, victim, rules, sight))
        {
            case AttackAttempt.Allowed(var attack):
                await show(triggerOrBlow.Take(attack, offHand).Messages, attacker);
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
}
