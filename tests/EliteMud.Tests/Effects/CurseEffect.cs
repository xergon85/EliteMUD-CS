using EliteMud.Application.Affects;
using EliteMud.Application.Effects;
using EliteMud.Application.Formulas;
using EliteMud.Application.Skills;
using EliteMud.Application.Stats;
using EliteMud.Game;
using EliteMud.Scripting;

namespace EliteMud.Tests.Effects;

/// <summary>Worsen the victim's hitroll by this much: a hostile effect only the tests have, which does no damage.</summary>
public readonly record struct Curse(int Penalty);

/// <summary>What a curse took from the victim's hitroll.</summary>
public readonly record struct Cursed(int Penalty);

/// <summary>
/// <c>test-curse</c>: it takes an attack, as damage does, and starts no fight. It shows what another hostile effect
/// costs: this file and one line where the kinds are added.
/// </summary>
public sealed class CurseEffect : EffectKind<HostileUse, Curse, Cursed>
{
    private static readonly NumberField<LevelInputs> Penalty =
        new("penalty", "hitroll it takes away", Randomness.Allowed) { AtLeast = 0 };

    public override string Kind => "test-curse";

    public override string Purpose => "worsens an enemy's hitroll";

    public override IReadOnlyList<EffectField> Fields => [Penalty];

    protected override Curse Resolve(BoundFields fields, HostileUse use) =>
        new(fields.Get(Penalty).At(new LevelInputs(use.Level)));

    protected override IEnumerable<SkillMessage> Tell(Cursed cursed, HostileUse use, EffectOwner owner) =>
        use.Attack.Messages("You cast $t on $N.", "You feel cursed.", "$N looks cursed.", owner.Name);
}

public sealed class CurseHandler : IEffectHandler<HostileUse, Curse, Cursed>
{
    public Cursed Apply(Curse curse, HostileUse use)
    {
        use.Attack.Victim.AddAffect(new Affect
        {
            Source = new AffectSource("test-curse", 1), Name = "Curse", DurationHours = 1, Origin = use.Origin,
            InvocationLevel = use.Level, Modifiers = [new StatModifier<Hitroll>(-curse.Penalty)]
        });
        return new Cursed(curse.Penalty);
    }
}
