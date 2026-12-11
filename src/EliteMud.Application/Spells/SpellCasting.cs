using EliteMud.Application.Combat;
using EliteMud.Application.Skills;
using EliteMud.Application.World;
using EliteMud.Game;

namespace EliteMud.Application.Spells;

/// <summary>
/// The magic of a spell (legacy call_magic, spell_parser.c:401), whoever casts it. It doesn't know how the spell or the
/// target was chosen; a player does that with <see cref="EliteMud.Application.Commands.CastCommand"/>.
/// </summary>
public sealed class SpellCasting(CombatDamage combatDamage, EffectiveStats stats)
{
    /// <summary>A harmful spell, which takes an attack. Only damage starts a fight; an affect alone doesn't.</summary>
    public SkillResult Harm(ISpellHandler spell, Attack attack)
    {
        var (caster, victim) = (attack.Attacker, attack.Victim);
        return Cast(spell, caster, victim, () => spell.CalculateDamage(caster, victim) is > 0 and var damage
            ? Damage(spell, attack, damage)
            : GiveAffect(spell, caster, victim));
    }

    /// <summary>Any other spell. The attack rules have no say in it.</summary>
    public SkillResult Help(ISpellHandler spell, ICombatant caster, ICombatant target)
    {
        if (spell.IsHarmful)
        {
            throw new ArgumentException($"{spell.Name} is harmful: it takes an {nameof(Attack)}.", nameof(spell));
        }

        return Cast(spell, caster, target, () => spell.CalculateHealing(caster, target) is > 0 and var healing
            ? Heal(spell, caster, target, healing)
            : GiveAffect(spell, caster, target));
    }

    /// <summary>What every spell has in common. A spell that fails costs as much as one that works.</summary>
    private static SkillResult Cast(
        ISpellHandler spell, ICombatant caster, ICombatant target, Func<IEnumerable<SkillMessage>> effect)
    {
        caster.UseMana(spell.ManaCost);
        caster.Wait(spell.WaitStateRounds);

        if (!spell.RollSuccess(caster, target))
        {
            return new SkillResult(Success: false,
            [
                new SkillMessage(SkillMessageTarget.Actor, $"You try to cast {spell.Name}, but fail!"),
                new SkillMessage(SkillMessageTarget.Others, "$n tries to cast a spell, but fails!")
            ]);
        }

        var messages = effect().ToList();
        if (caster.TryImproveSpell(spell.SpellType))
        {
            messages.Add(new SkillMessage(
                SkillMessageTarget.Actor, $"Your proficiency in {spell.Name} has improved!"));
        }

        return SkillResult.Succeeded(messages.ToArray());
    }

    private IEnumerable<SkillMessage> Damage(ISpellHandler spell, Attack attack, int damage)
    {
        var outcome = combatDamage.Apply(attack, damage);
        return attack.Messages(
            toAttacker: $"Your {spell.Name} hits $N! [{outcome.Damage}]",
            toVictim: $"$n casts {spell.Name} at you! [{outcome.Damage}]",
            toOthers: $"$n casts {spell.Name} at $N! [{outcome.Damage}]").Concat(outcome.Messages);
    }

    private IEnumerable<SkillMessage> Heal(ISpellHandler spell, ICombatant caster, ICombatant target, int healing)
    {
        // A mob's maximum can be more than hit points can hold
        var maximum = Math.Min(stats.Get(target, AffectLocation.MaxHit), short.MaxValue);
        var before = target.HitPoints;
        target.HitPoints = (short)Math.Min(before + healing, maximum);
        var healed = target.HitPoints - before;

        return target == caster
            ?
            [
                new(SkillMessageTarget.Actor, $"You cast {spell.Name} and heal yourself for {healed} hit points."),
                new(SkillMessageTarget.Others, $"$n casts {spell.Name} on $mself.")
            ]
            :
            [
                new(SkillMessageTarget.Actor,
                    $"You cast {spell.Name} on $N, healing them for {healed} hit points.", target),
                new(SkillMessageTarget.Victim,
                    $"$n casts {spell.Name} on you, healing you for {healed} hit points.", target),
                new(SkillMessageTarget.Others, $"$n casts {spell.Name} on $N.", target)
            ];
    }

    private static IEnumerable<SkillMessage> GiveAffect(ISpellHandler spell, ICombatant caster, ICombatant target)
    {
        // One affect per spell for now (#59): a second of the same type would replace the first
        var affect = spell.CreateAffects(caster, target).FirstOrDefault();
        if (affect != null)
        {
            target.AddAffect(affect);
        }

        // An affect without a text of its own is told as a cast
        var (felt, seen) = (affect?.ToCharMessage, affect?.ToRoomMessage);
        if (target == caster)
        {
            yield return new SkillMessage(SkillMessageTarget.Actor, felt ?? $"You cast {spell.Name} on yourself.");
            seen ??= felt == null ? $"$n casts {spell.Name}." : null;
        }
        else
        {
            yield return new SkillMessage(SkillMessageTarget.Actor, $"You cast {spell.Name} on $N.", target);
            yield return new SkillMessage(
                SkillMessageTarget.Victim, felt ?? $"$n casts {spell.Name} on you.", target);
            seen ??= felt == null ? $"$n casts {spell.Name} on $N." : null;
        }

        if (seen != null)
        {
            yield return new SkillMessage(SkillMessageTarget.Others, seen, target);
        }
    }
}
