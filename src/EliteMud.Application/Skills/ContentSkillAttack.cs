using EliteMud.Application.Combat;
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
    ContentSkill skill, CombatDamage combat, IWorldState world, Random random, ILogger<ContentSkillAttack> log)
    : IAttackSkill
{
    private readonly StillHere _stillHere = new(world);

    public SkillId Id => skill.SkillId;

    /// <summary>What its file says (waitStateRounds).</summary>
    public int WaitRounds => skill.WaitStateRounds;

    public Trigger? Trigger => skill.Trigger;

    public string? WhyNot(ICombatant attacker) => skill.WhyNot(attacker);

    public SkillResult Use(Attack attack)
    {
        var attacker = attack.Attacker;
        if (WhyNot(attacker) is { } reason)
        {
            return SkillResult.Failed(reason);
        }

        bool hits;
        ContentSkill.Told told;
        List<PreparedEffect> effects;
        try
        {
            hits = skill.Hits(attack);
            told = Draw();
            var use = new HostileUse(attack, attacker.Level, new AffectOrigin("skill", Id.Value));
            effects = (hits ? told.OnHit : told.OnMiss).Select(effect => effect.Prepare(use)).ToList();
        }
        catch (FormulaEvaluationException error)
        {
            // A content formula failed: the builder's to fix, so the fight goes on (docs/intents/29-formula-limit.md)
            log.LogError(error, "{Attacker} used {Skill} (skill {Id}), which stopped at a broken formula",
                attacker.Name, skill.Name, Id.Value);
            return SkillResult.Failed(SkillResult.BrokenFormula);
        }

        var messages = hits ? Hit(attack, told, effects) : Miss(attack, told, effects);
        attacker.Wait(WaitRounds);
        return SkillResult.Succeeded([.. messages]);
    }

    private ContentSkill.Told Draw() =>
        skill.Texts.Count == 1 ? skill.Texts[0] : skill.Texts[random.Next(1, skill.Texts.Count + 1) - 1];

    /// <summary>
    /// The fight starts, whatever the effects are, and they come after it. Hitting is how the attacker gets better at it.
    /// </summary>
    private List<SkillMessage> Hit(Attack attack, ContentSkill.Told told, List<PreparedEffect> effects)
    {
        combat.StartFight(attack);
        var messages = Apply(attack, effects);

        // Whatever hurts tells the hit, with how much it was; otherwise nothing has told it yet
        if (messages.Count == 0)
        {
            messages.AddRange(attack.Messages(told.Texts.Hit));
        }

        if (attack.Attacker.TryImprove(Id))
        {
            messages.Add(new SkillMessage(SkillMessageTarget.Actor, $"Your skill - {skill.Name} - just improved!"));
        }

        return messages;
    }

    /// <summary>An attack for 0 damage, which starts the fight and can still make the victim flee or bleed.</summary>
    private List<SkillMessage> Miss(Attack attack, ContentSkill.Told told, List<PreparedEffect> effects)
    {
        var messages = attack.Messages(told.Texts.Miss).Concat(combat.Apply(attack, 0).Messages).ToList();
        messages.AddRange(Apply(attack, effects));
        return messages;
    }

    /// <summary>The effects in order, but for those on a victim who has died or left by then.</summary>
    private List<SkillMessage> Apply(Attack attack, List<PreparedEffect> effects)
    {
        var messages = new List<SkillMessage>();
        foreach (var effect in effects)
        {
            if (!effect.OnTarget || _stillHere.WhyNot(attack.Attacker, attack.Victim) is null)
            {
                messages.AddRange(effect.Apply().Messages);
            }
        }

        return messages;
    }
}
