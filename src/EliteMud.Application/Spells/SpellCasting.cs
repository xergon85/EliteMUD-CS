using EliteMud.Application.Affects;
using EliteMud.Application.Combat;
using EliteMud.Application.Effects;
using EliteMud.Application.Skills;
using EliteMud.Application.World;
using EliteMud.Game;
using EliteMud.Scripting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace EliteMud.Application.Spells;

/// <summary>
/// What every spell has in common (legacy do_cast and call_magic, spell_parser.c:656 and 401), whoever casts it. It
/// doesn't know how the spell or the target was chosen; a player does that with
/// <see cref="EliteMud.Application.Commands.CastCommand"/>.
/// </summary>
public sealed class SpellCasting(
    CombatDamage combatDamage,
    EffectiveStats stats,
    IWorldState world,
    MagicWords magicWords,
    Random? random = null,
    ILogger<SpellCasting>? log = null)
{
    /// <summary>What the caster is told when the content's formula for the spell fails as it is cast.</summary>
    public const string BrokenSpell = "Something is wrong with that spell, and nothing happens.";

    private readonly Random _random = random ?? Random.Shared;
    private readonly ILogger _log = log ?? NullLogger<SpellCasting>.Instance;

    /// <summary>
    /// Why the caster can't cast it now, or null. Ask before looking for a target: it costs nothing, while
    /// <see cref="Harm"/> and <see cref="Help"/> always cost something.
    /// </summary>
    public static string? WhyNot(ISpellHandler spell, ICombatant caster)
    {
        if (caster.Position < spell.MinimumPosition)
        {
            return caster.Position switch
            {
                Position.Sleeping => "You dream about great magical powers.",
                Position.Resting => "You can't concentrate enough while resting.",
                Position.Sitting => "You can't do this sitting!",
                Position.Fighting => "Impossible!  You can't concentrate enough!",
                _ => "It seems like you're in a pretty bad shape!"
            };
        }

        if (caster.GetSpell(spell.Id) == 0)
        {
            return "Sorry, you can't do that.";
        }

        return caster.HasMana(spell.ManaCost) ? null : "You can't summon enough energy to cast the spell.";
    }

    /// <summary>A harmful spell, which takes an attack. Only damage starts a fight; an affect alone doesn't.</summary>
    public SkillResult Harm(ISpellHandler spell, Attack attack)
    {
        var (caster, victim) = (attack.Attacker, attack.Victim);
        return Cast(spell, caster, () =>
        {
            if (spell.CalculateDamage(caster, victim) is { } damage)
            {
                return () => Damage(spell, attack, damage);
            }

            var affect = Affect(spell, caster);
            return () => GiveAffect(spell, affect, caster, victim);
        });
    }

    /// <summary>Any other spell. The attack rules have no say in it.</summary>
    public SkillResult Help(ISpellHandler spell, ICombatant caster, ICombatant target)
    {
        if (spell.IsHarmful)
        {
            throw new ArgumentException($"{spell.Name} is harmful: it takes an {nameof(Attack)}.", nameof(spell));
        }

        IEffectOutcome? outcome = null;
        var result = Cast(spell, caster, () =>
        {
            if (spell.Effect is not { } effect)
            {
                var affect = Affect(spell, caster);
                return () => GiveAffect(spell, affect, caster, target);
            }

            var prepared = effect.Prepare(new EffectUse(spell, caster, target, caster.Level));
            return () =>
            {
                outcome = prepared.Apply();
                return outcome.Messages;
            };
        });
        return result with { Effect = outcome };
    }

    /// <param name="prepare">
    /// Works out what the spell does, every formula included, changing nothing, and returns what does it. A formula of
    /// the content's that fails here costs the caster nothing but the wait: it is logged, and the spell does nothing.
    /// </param>
    private SkillResult Cast(
        ISpellHandler spell, ICombatant caster, Func<Func<IEnumerable<SkillMessage>>> prepare)
    {
        magicWords.Say(caster, spell.Name);
        caster.Wait(spell.WaitStateRounds);

        // 101 always fails, however well they know it
        if (_random.Next(1, 102) > caster.GetSpell(spell.Id))
        {
            caster.UseMana(spell.ManaCost / 2);
            return SkillResult.Failed("You lost your concentration!");
        }

        if (world.World.GetRoom(caster.RoomId).Flags.HasFlag(RoomFlags.NoMagic))
        {
            return new SkillResult(Success: false,
            [
                new SkillMessage(SkillMessageTarget.Actor, "Your magic fizzles out and dies."),
                new SkillMessage(SkillMessageTarget.Others, "$n's magic fizzles out and dies.")
            ]);
        }

        Func<IEnumerable<SkillMessage>> effect;
        try
        {
            effect = prepare();
        }
        catch (FormulaEvaluationException error)
        {
            _log.LogError(error, "[Cast] {Caster} cast {Spell} ({Id}), whose formula failed: nothing happened",
                caster.Name, spell.Name, spell.Id.Value);
            return SkillResult.Failed(BrokenSpell);
        }

        caster.UseMana(spell.ManaCost);
        var messages = effect().ToList();
        if (caster.TryImproveSpell(spell.Id))
        {
            messages.Add(new SkillMessage(
                SkillMessageTarget.Actor, "Your proficiency in $t has improved!", Text: spell.Name));
        }

        return SkillResult.Succeeded(messages.ToArray());
    }

    /// <summary>
    /// Legacy mag_damage (magic.c:125): magic resistance stops the spell, with no damage and no fight; a save halves
    /// the damage.
    /// </summary>
    private IEnumerable<SkillMessage> Damage(ISpellHandler spell, Attack attack, int damage)
    {
        if (stats.MagicResists(attack.Victim))
        {
            return attack.Messages(
                toAttacker: "Your magic fails to affect $N.",
                toVictim: "$n's magic fails to affect you.",
                toOthers: "$n's spell fails to affect $N.");
        }

        if (spell.DamageSave is { } save && stats.Saves(attack.Victim, save))
        {
            damage /= 2;
        }

        var outcome = combatDamage.Apply(attack, damage);
        return attack.Messages(
            toAttacker: $"Your $t hits $N! [{outcome.Damage}]",
            toVictim: $"$n casts $t at you! [{outcome.Damage}]",
            toOthers: $"$n casts $t at $N! [{outcome.Damage}]",
            spell.Name).Concat(outcome.Messages);
    }

    /// <summary>The spell's own affect, worked out for this cast, if it has one.</summary>
    private static Affect? Affect(ISpellHandler spell, ICombatant caster) =>
        spell.Affect?.Give(caster.Level, AffectOrigin.Cast(spell.Id));

    private static IEnumerable<SkillMessage> GiveAffect(
        ISpellHandler spell, Affect? affect, ICombatant caster, ICombatant target)
    {
        if (affect != null)
        {
            target.AddAffect(affect);
        }

        return AffectMessages.Cast(spell.Affect, spell.Name, caster, target);
    }
}
