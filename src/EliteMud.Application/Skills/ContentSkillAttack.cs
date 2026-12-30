using EliteMud.Application.Combat;
using EliteMud.Application.Commands.Shared;
using EliteMud.Application.Effects;
using EliteMud.Application.World;
using EliteMud.Game;
using EliteMud.Scripting;
using Microsoft.Extensions.Logging;

namespace EliteMud.Application.Skills;

/// <summary>
/// Uses any skill that is made by its file: can they, does it hit, what it does, the texts, whether they get better at it,
/// and the wait. Everything is worked out before anything happens, so a formula that fails hurts nobody and costs
/// nothing.
/// </summary>
/// <param name="random">Which set of texts a use is told by, for a skill with several</param>
public sealed class ContentSkillAttack(
    ContentSkill skill, CombatDamage combat, IWorldState world, Things things, Random random,
    ILogger<ContentSkillAttack> log)
    : IAttackSkill
{
    private readonly StillHere _stillHere = new(world);

    public SkillId Id => skill.SkillId;

    /// <summary>What its file says (waitStateRounds).</summary>
    public int WaitRounds => skill.WaitStateRounds;

    public Trigger? Trigger => skill.Trigger;

    public string? OnYourself => skill.OnYourself;

    public string? OnNobody => skill.OnNobody;

    public string? WhyNot(ICombatant attacker) => skill.WhyNot(attacker);

    public string? WhyNotReady(ICombatant attacker) => skill.WhyNotReady(attacker);

    public string? WhyNotOn(ICombatant victim, ObjectInstance? wielded) => skill.WhyNotOn(victim, wielded);

    public bool OnlyOpponent => skill.OnlyOpponent;

    public SkillResult Use(Attack attack)
    {
        var attacker = attack.Attacker;
        if ((WhyNot(attacker) ?? WhyNotOn(attack.Victim, things.WieldedBy(attack.Victim, attacker))) is { } reason)
        {
            return SkillResult.Failed(new SkillMessage(SkillMessageTarget.Actor, reason, attack.Victim));
        }

        PreparedUse use;
        try
        {
            use = Prepare(attack);
        }
        catch (FormulaEvaluationException error)
        {
            // A content formula failed: the builder's to fix, so the fight goes on (docs/intents/29-formula-limit.md)
            log.LogError(error, "{Attacker} used {Skill} (skill {Id}), which stopped at a broken formula",
                attacker.Name, skill.Name, Id.Value);
            return SkillResult.Failed(SkillResult.BrokenFormula);
        }

        var messages = use.Apply();
        attacker.Wait(WaitRounds);
        return SkillResult.Succeeded([.. messages]);
    }

    /// <summary>
    /// Asks the checks and works out the effects. Applying it pays for the checks, does what came of them, tells it, and
    /// may make the attacker better at the skill.
    /// </summary>
    public PreparedUse Prepare(Attack attack)
    {
        var result = skill.Check(attack);
        var told = Draw();
        var use = new HostileUse(attack, attack.Attacker.Level, AffectOrigin.Skill(Id));
        var effects = (result.Failed is null ? told.OnHit : told.OnMiss).Select(effect => effect.Prepare(use)).ToList();
        return new PreparedUse(() =>
        {
            foreach (var check in result.Asked)
            {
                check.Pay(attack);
            }

            var messages = result.Failed is null ? Hit(attack, told, effects) : Miss(attack, told, effects);
            if (result.Failed is null or { ImprovesWhenFailed: true })
            {
                messages.AddRange(Improve(attack.Attacker));
            }

            return messages;
        });
    }

    /// <summary>Whoever doesn't know it at all doesn't learn it by trying.</summary>
    private IEnumerable<SkillMessage> Improve(ICombatant attacker) =>
        attacker.GetProficiency(Id) > 0 && attacker.TryImprove(Id)
            ? [new SkillMessage(SkillMessageTarget.Actor, $"Your skill - {skill.Name} - just improved!")]
            : [];

    private ContentSkill.Told Draw() =>
        skill.Texts.Count == 1 ? skill.Texts[0] : skill.Texts[random.Next(1, skill.Texts.Count + 1) - 1];

    /// <summary>The fight starts, whatever the effects are, and they come after it.</summary>
    private List<SkillMessage> Hit(Attack attack, ContentSkill.Told told, List<PreparedEffect> effects)
    {
        combat.StartFight(attack);
        var outcomes = Apply(attack, effects);
        var messages = outcomes.SelectMany(outcome => outcome.Messages).ToList();

        // An effect that says more than what it adds has told the hit, such as one that hurts, with how much it was
        if (!outcomes.Any(outcome => outcome is { OnlyAdds: false, Messages.Count: > 0 }))
        {
            messages.InsertRange(0, attack.Messages(told.Texts.Hit));
        }

        return messages;
    }

    /// <summary>
    /// An attack for 0 damage, which starts the fight and can still make the victim flee or bleed, unless a miss of this
    /// skill starts none.
    /// </summary>
    private List<SkillMessage> Miss(Attack attack, ContentSkill.Told told, List<PreparedEffect> effects)
    {
        var messages = attack.Messages(told.Texts.Miss).ToList();
        if (skill.MissStartsFight)
        {
            messages.AddRange(combat.Apply(attack, 0).Messages);
        }

        messages.AddRange(Apply(attack, effects).SelectMany(outcome => outcome.Messages));
        return messages;
    }

    /// <summary>What the effects did, in order, but for those on a victim who has died or left by then.</summary>
    private List<IEffectOutcome> Apply(Attack attack, List<PreparedEffect> effects)
    {
        var outcomes = new List<IEffectOutcome>();
        foreach (var effect in effects)
        {
            if (!effect.OnTarget || _stillHere.WhyNot(attack.Attacker, attack.Victim) is null)
            {
                outcomes.Add(effect.Apply());
            }
        }

        return outcomes;
    }
}
