using System.Diagnostics.CodeAnalysis;
using EliteMud.Application.Combat;
using EliteMud.Application.Effects;
using EliteMud.Application.Formulas;
using EliteMud.Game;
using EliteMud.Scripting;

namespace EliteMud.Application.Skills;

/// <summary>
/// A skill its file makes of effects, with no class of its own: what it takes to use it, when it hits, and what happens
/// then. It is bound once, when the content loads. Using it is <see cref="ContentSkillAttack"/>.
/// </summary>
public sealed class ContentSkill : ISkillHandler, IFormulaSource
{
    private readonly SkillMetadata _metadata;
    private readonly SkillUse _use;
    private readonly FormulaSlot? _chance;
    private readonly FormulaSlot? _triggerChance;
    private readonly FormulaEvaluator _formulas;

    private ContentSkill(SkillMetadata metadata, SkillUse use, FormulaEvaluator formulas, IReadOnlyList<Told> texts)
    {
        (_metadata, _use, _formulas, Texts) = (metadata, use, formulas, texts);
        _chance = use.Chance is { } chance ? Slot(metadata.WrittenAs("chance"), chance) : null;
        if (use.Trigger is { } trigger)
        {
            _triggerChance = Slot(trigger.At, trigger.Chance);
            Trigger = new Trigger(metadata.Id, new TriggerChance.Formula(_triggerChance.Name, trigger.Chance));
        }

        FormulaSlot Slot(string at, string formula) =>
            new($"{metadata.Name}.{at}", formula, typeof(SkillChanceInputs), FormulaResult.Boolean);
    }

    public SkillId SkillId => _metadata.Id;

    public string Name => _metadata.Name;

    public string Description => _metadata.Description;

    public int MinimumLevel => _metadata.MinimumLevel;

    public int WaitStateRounds => _metadata.WaitStateRounds;

    /// <summary>The sets of texts, at least one, each with the skill's effects as that set tells them.</summary>
    public IReadOnlyList<Told> Texts { get; }

    /// <summary>When it happens by itself, for whoever knows it; null when its file doesn't say.</summary>
    public Trigger? Trigger { get; }

    /// <summary>The chances and every effect's formulas, once each and not once for each set of texts.</summary>
    public IEnumerable<FormulaSlot> FormulaSlots =>
        new[] { _triggerChance, _chance }.OfType<FormulaSlot>()
            .Concat(Texts[0].OnHit.Concat(Texts[0].OnMiss).SelectMany(effect => effect.FormulaSlots));

    /// <summary>The skill its file makes, or every reason it can't be used, each at its path in the file.</summary>
    public static bool TryBind(
        SkillMetadata metadata, SkillUse use, EffectCatalog effects, FormulaEvaluator formulas,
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
            var owner = new EffectOwner(new AffectSource("skill", metadata.Id.Value), metadata.Name) { Texts = set };
            var setProblems = new List<ContentProblem>();
            texts.Add(new Told(set, Bind(use.OnHit), Bind(use.OnMiss)));
            if (texts.Count == 1)
            {
                found.AddRange(setProblems);
            }

            List<IBoundEffect<HostileUse>> Bind(IReadOnlyList<SpellEffect> written)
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
        skill = found.Count > 0 ? null : new ContentSkill(metadata, use, formulas, texts);
        return skill is not null;
    }

    /// <summary>Whether their position and what they wear will do. Knowing the skill, and its level, are no part of it.</summary>
    public bool CanUse(ICombatant user) => WhyNot(user) is null;

    public string GetCannotUseMessage(ICombatant user) => WhyNot(user) ?? "You can't use that skill right now.";

    /// <summary>Why this character can't use it at all right now, or null if they can.</summary>
    public string? WhyNot(ICombatant user) =>
        PositionCheck.WhyNot(user, _use.MinimumPosition)
        ?? _use.Requires.FirstOrDefault(required => !user.Equipment.ContainsKey(required.Slot))?.Message;

    /// <summary>
    /// Whether this use hits: always without a chance. Whoever doesn't know the skill always misses, whatever the chance
    /// says (legacy lets anyone try, e.g. do_kick, act.offensive.c:649).
    /// </summary>
    /// <exception cref="FormulaEvaluationException">If the chance's formula fails</exception>
    public bool Hits(Attack attack)
    {
        var proficiency = attack.Attacker.GetProficiency(SkillId);
        return proficiency > 0 && (_chance is null || _formulas.EvaluateBool(
            _chance.Formula!,
            new SkillChanceInputs(proficiency, attack.Attacker.Level, attack.Victim.ArmorClass),
            _chance.Name));
    }

    /// <summary>One set of texts, and the effects bound to tell what they do by it.</summary>
    public sealed record Told(
        SkillTexts Texts,
        IReadOnlyList<IBoundEffect<HostileUse>> OnHit,
        IReadOnlyList<IBoundEffect<HostileUse>> OnMiss);
}
