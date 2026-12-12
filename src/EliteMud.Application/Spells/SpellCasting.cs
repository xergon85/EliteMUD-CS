using EliteMud.Application.Combat;
using EliteMud.Application.Skills;
using EliteMud.Application.World;
using EliteMud.Game;

namespace EliteMud.Application.Spells;

/// <summary>
/// What every spell has in common (legacy do_cast and call_magic, spell_parser.c:656 and 401), whoever casts it. It
/// doesn't know how the spell or the target was chosen; a player does that with
/// <see cref="EliteMud.Application.Commands.CastCommand"/>.
/// </summary>
public sealed class SpellCasting(
    CombatDamage combatDamage, EffectiveStats stats, IWorldState world, MagicWords magicWords, Random? random = null)
{
    private readonly Random _random = random ?? Random.Shared;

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

        if (caster.GetSpell(spell.SpellType) == 0)
        {
            return "Sorry, you can't do that.";
        }

        return caster.HasMana(spell.ManaCost) ? null : "You can't summon enough energy to cast the spell.";
    }

    /// <summary>A harmful spell, which takes an attack. Only damage starts a fight; an affect alone doesn't.</summary>
    public SkillResult Harm(ISpellHandler spell, Attack attack)
    {
        var (caster, victim) = (attack.Attacker, attack.Victim);
        return Cast(spell, caster, () => spell.CalculateDamage(caster, victim) is { } damage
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

        return Cast(spell, caster, () => spell.CalculateHealing(caster, target) is { } healing
            ? Heal(spell, caster, target, healing)
            : GiveAffect(spell, caster, target));
    }

    private SkillResult Cast(ISpellHandler spell, ICombatant caster, Func<IEnumerable<SkillMessage>> effect)
    {
        magicWords.Say(caster, spell.Name);
        caster.Wait(spell.WaitStateRounds);

        // 101 always fails, however well they know it
        if (_random.Next(1, 102) > caster.GetSpell(spell.SpellType))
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

        caster.UseMana(spell.ManaCost);
        var messages = effect().ToList();
        if (caster.TryImproveSpell(spell.SpellType))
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
                new(SkillMessageTarget.Actor,
                    $"You cast $t and heal yourself for {healed} hit points.", Text: spell.Name),
                new(SkillMessageTarget.Others, "$n casts $t on $mself.", Text: spell.Name)
            ]
            :
            [
                new(SkillMessageTarget.Actor,
                    $"You cast $t on $N, healing them for {healed} hit points.", target, spell.Name),
                new(SkillMessageTarget.Victim,
                    $"$n casts $t on you, healing you for {healed} hit points.", target, spell.Name),
                new(SkillMessageTarget.Others, "$n casts $t on $N.", target, spell.Name)
            ];
    }

    private static IEnumerable<SkillMessage> GiveAffect(ISpellHandler spell, ICombatant caster, ICombatant target)
    {
        var affects = spell.CreateAffects(caster, target);
        target.AddAffects(affects);

        // An affect without a text of its own is told as a cast; a spell with several tells its first one's
        var affect = affects.FirstOrDefault();
        var (felt, seen) = (affect?.ToCharMessage, affect?.ToRoomMessage);
        if (target == caster)
        {
            yield return new SkillMessage(
                SkillMessageTarget.Actor, felt ?? "You cast $t on yourself.", Text: spell.Name);
            seen ??= felt == null ? "$n casts $t." : null;
        }
        else
        {
            yield return new SkillMessage(SkillMessageTarget.Actor, "You cast $t on $N.", target, spell.Name);
            yield return new SkillMessage(SkillMessageTarget.Victim, felt ?? "$n casts $t on you.", target, spell.Name);
            seen ??= felt == null ? "$n casts $t on $N." : null;
        }

        if (seen != null)
        {
            yield return new SkillMessage(SkillMessageTarget.Others, seen, target, spell.Name);
        }
    }
}
