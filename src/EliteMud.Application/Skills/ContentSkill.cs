using System.Diagnostics.CodeAnalysis;
using EliteMud.Application.Combat;
using EliteMud.Application.Effects;
using EliteMud.Application.Formulas;
using EliteMud.Game;
using EliteMud.Scripting;

namespace EliteMud.Application.Skills;

/// <summary>
/// A skill its file makes of checks and effects, with no class of its own: what it takes to use it, when it hits, and what
/// happens then. It is bound once, when the content loads. Using it is <see cref="ContentSkillAttack"/>.
/// </summary>
public sealed class ContentSkill : ISkillHandler, IFormulaSource
{
    private readonly SkillMetadata _metadata;
    private readonly SkillUse _use;
    private readonly IReadOnlyList<ISkillCheck> _checks;
    private readonly FormulaSlot? _triggerChance;

    private ContentSkill(
        SkillMetadata metadata, SkillUse use, IReadOnlyList<ISkillCheck> checks, IReadOnlyList<Told> texts)
    {
        (_metadata, _use, _checks, Texts) = (metadata, use, checks, texts);
        if (use.Trigger is { } trigger)
        {
            _triggerChance = SkillChanceInputs.Slot(metadata, trigger.At, trigger.Chance);
            Trigger = new Trigger(metadata.Id, new TriggerChance.Formula(_triggerChance.Name, trigger.Chance));
        }
    }

    public SkillId SkillId => _metadata.Id;

    public string Name => _metadata.Name;

    public int WaitStateRounds => _metadata.WaitStateRounds;

    /// <summary>What whoever types it at themselves is told, if its file says.</summary>
    public string? OnYourself => _use.OnYourself;

    /// <summary>What whoever types it without anyone to use it on is told, if its file says.</summary>
    public string? OnNobody => _use.OnNobody;

    /// <summary>Whether typing it uses it on the one the user fights, whatever comes after the word.</summary>
    public bool OnlyOpponent => _use.Target == SkillTargetType.Opponent;

    /// <summary>Whether a miss is an attack for 0 damage; otherwise it is only told.</summary>
    public bool MissStartsFight => _use.MissStartsFight;

    /// <summary>The other skills its effects name, once each and not once for each set of texts.</summary>
    public IReadOnlyList<SkillReference> OtherSkills =>
        Texts[0].OnHit.Concat(Texts[0].OnMiss).Select(effect => effect.OtherSkill).OfType<SkillReference>().ToList();

    /// <summary>The sets of texts, at least one, each with the skill's effects as that set tells them.</summary>
    public IReadOnlyList<Told> Texts { get; }

    /// <summary>When it happens by itself, for whoever knows it; null when its file doesn't say.</summary>
    public Trigger? Trigger { get; }

    /// <summary>The checks', the trigger's and every effect's formulas, once each and not once for each set of texts.</summary>
    public IEnumerable<FormulaSlot> FormulaSlots =>
        new[] { _triggerChance }.OfType<FormulaSlot>()
            .Concat(_checks.SelectMany(check => check.FormulaSlots))
            .Concat(Texts[0].OnHit.Concat(Texts[0].OnMiss).SelectMany(effect => effect.FormulaSlots));

    /// <summary>The skill its file makes, or every reason it can't be used, each at its path in the file.</summary>
    public static bool TryBind(
        SkillMetadata metadata, SkillUse use, EffectCatalog effects, SkillChecks checks,
        [NotNullWhen(true)] out ContentSkill? skill, out IReadOnlyList<ContentProblem> problems)
    {
        var found = new List<ContentProblem>();
        if (use.Messages.Count == 0)
        {
            found.Add(new ContentProblem("", "a skill needs at least one set of texts"));
        }

        var texts = new List<Told>();
        foreach (var set in use.Messages)
        {
            // The effects say what they do by the texts they are bound with, so each set has its own
            var onHit = new EffectOwner(AffectSource.Skill(metadata.Id), metadata.Name) { Texts = set };
            var setProblems = new List<ContentProblem>();
            texts.Add(new Told(set, Bind(use.OnHit, onHit), Bind(use.OnMiss, onHit with { Missed = true })));
            if (texts.Count == 1)
            {
                found.AddRange(setProblems);
            }

            List<IBoundEffect<HostileUse>> Bind(IReadOnlyList<SpellEffect> written, EffectOwner owner)
            {
                var bound = new List<IBoundEffect<HostileUse>>();
                foreach (var effect in written)
                {
                    var binding = effects.Bind(effect, owner);
                    setProblems.AddRange(binding.Problems);
                    if (binding.Hostile == false)
                    {
                        setProblems.Add(new ContentProblem(effect.Locate(""),
                            $"{effect.At} ({effect.Kind}) helps someone; a skill's effects are for an enemy"));
                    }

                    if (binding.Effect is IBoundEffect<HostileUse> hostile)
                    {
                        bound.Add(hostile);
                    }
                }

                return bound;
            }
        }

        problems = found;
        skill = found.Count > 0 ? null : new ContentSkill(metadata, use, checks.Bind(metadata, use.Checks), texts);
        return skill is not null;
    }

    /// <summary>Whether their position, their movement and what they wear will do. Knowing the skill is no part of it.</summary>
    public bool CanUse(ICombatant user) => WhyNot(user) is null;

    public string GetCannotUseMessage(ICombatant user) => WhyNot(user) ?? "You can't use that skill right now.";

    /// <summary>Why this character can't use it at all right now, or null if they can.</summary>
    public string? WhyNot(ICombatant user) =>
        WhyNotReady(user) ?? _use.Requires.FirstOrDefault(required => !required.MetByUser(user))?.Message;

    /// <summary>
    /// Why their position won't do, or that they are too exhausted; null when neither is in the way. It is the same for
    /// every skill, so no file says it.
    /// </summary>
    public string? WhyNotReady(ICombatant user) =>
        PositionCheck.WhyNot(user, _use.MinimumPosition) ?? Exhaustion.WhyNot(user);

    /// <summary>
    /// Why it can't be used on this victim right now, as an act() template where $N is the victim, or null if it can.
    /// </summary>
    /// <param name="wielded">What the user sees the victim wield; null for nothing</param>
    public string? WhyNotOn(ICombatant victim, ObjectInstance? wielded) =>
        _use.Requires.FirstOrDefault(required => !required.MetByVictim(victim, wielded))?.Message;

    /// <summary>
    /// Asks the checks in order, up to the first that fails. They alone say whether it hits: whoever doesn't know the skill
    /// may try, and their roll is with a skill of 0 (as in legacy, e.g. do_kick, act.offensive.c:649).
    /// </summary>
    /// <exception cref="FormulaEvaluationException">If a check's formula fails</exception>
    public Checked Check(Attack attack)
    {
        for (var index = 0; index < _checks.Count; index++)
        {
            if (!_checks[index].Passes(attack))
            {
                return new Checked(_checks.Take(index + 1).ToList(), _checks[index]);
            }
        }

        return new Checked(_checks, Failed: null);
    }

    /// <summary>What came of the checks for one use.</summary>
    /// <param name="Asked">Those that were asked: none after the one that failed</param>
    /// <param name="Failed">The one that made it a miss; null for a hit</param>
    public sealed record Checked(IReadOnlyList<ISkillCheck> Asked, ISkillCheck? Failed);

    /// <summary>One set of texts, and the effects bound to tell what they do by it.</summary>
    public sealed record Told(
        SkillTexts Texts,
        IReadOnlyList<IBoundEffect<HostileUse>> OnHit,
        IReadOnlyList<IBoundEffect<HostileUse>> OnMiss);
}
