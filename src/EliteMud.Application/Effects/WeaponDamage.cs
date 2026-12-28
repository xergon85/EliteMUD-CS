using EliteMud.Application.Combat;
using EliteMud.Application.Formulas;
using EliteMud.Application.Skills;
using EliteMud.Game;
using EliteMud.Scripting;

namespace EliteMud.Application.Effects;

/// <summary>
/// <c>weapon_damage</c> in the content: what an ordinary blow with the attacker's weapon does, times a number. It is damage
/// from then on, without a save and without a dodge or a parry. The blow is rolled when the use is worked out, before the
/// fight starts: starting it puts a sleeper on their feet, and a sleeper takes more.
/// </summary>
/// <param name="melee">The game's melee roll, asked for at the use: content is bound before there is a world</param>
public sealed class WeaponDamageEffect(Func<MeleeRoll> melee) : EffectKind<HostileUse, Damage, DamageResult>
{
    private static readonly NumberField<LevelInputs> Times =
        new("times", "what the weapon's damage is multiplied by", Randomness.Allowed) { AtLeast = 0 };

    public override string Kind => "weapon_damage";

    public override string Purpose => "hurts an enemy as a blow with the attacker's weapon does, times a number";

    public override IReadOnlyList<EffectField> Fields => [Times];

    public override bool ForSkillsOnly => true;

    protected override Damage Resolve(BoundFields fields, HostileUse use)
    {
        long times = fields.Get(Times).At(new LevelInputs(use.Level));
        var blow = melee().Damage(use.Attack.Attacker, use.Attack.Victim);
        return new Damage((int)Math.Min(blow * times, int.MaxValue), new SaveChoice.None());
    }

    protected override IEnumerable<SkillMessage> Tell(DamageResult result, HostileUse use, EffectOwner owner) =>
        result is DamageResult.Hit(_, var outcome)
            ? DamageEffect.Hurt(outcome, use.Attack, owner).Concat(outcome.Messages)
            : [];
}
