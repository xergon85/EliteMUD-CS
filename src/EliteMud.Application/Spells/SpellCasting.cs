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

        if (caster.GetProficiency(spell.Id) == 0)
        {
            return "Sorry, you can't do that.";
        }

        return caster.HasMana(spell.ManaCost) ? null : "You can't summon enough energy to cast the spell.";
    }

    /// <summary>A harmful spell, at whoever the attack is against.</summary>
    /// <exception cref="ArgumentException">If its effect takes no attack</exception>
    public SkillResult Harm(ISpellHandler spell, Attack attack) =>
        Cast(spell, attack.Attacker, new HostileUse(attack, attack.Attacker.Level, AffectOrigin.Cast(spell.Id)));

    /// <summary>Any other spell. The attack rules have no say in it.</summary>
    /// <exception cref="ArgumentException">If its effect takes an <see cref="Attack"/></exception>
    public SkillResult Help(ISpellHandler spell, ICombatant caster, ICombatant target) =>
        Cast(spell, caster, new FriendlyUse(caster, target, caster.Level, AffectOrigin.Cast(spell.Id)));

    /// <remarks>
    /// The effect is prepared, every formula included, before it is paid for. A formula of the content's that fails
    /// there costs the caster nothing but the wait: it is logged, and the spell does nothing.
    /// </remarks>
    private SkillResult Cast<TUse>(ISpellHandler spell, ICombatant caster, TUse use) where TUse : IEffectUse
    {
        if (spell.Effect is not IBoundEffect<TUse> effect)
        {
            throw new ArgumentException($"{spell.Name} can't be cast with a {typeof(TUse).Name}.", nameof(spell));
        }

        magicWords.Say(caster, spell.Name);
        caster.Wait(spell.WaitStateRounds);

        // 101 always fails, however well they know it
        if (_random.Next(1, 102) > caster.GetProficiency(spell.Id))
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

        PreparedEffect prepared;
        try
        {
            prepared = effect.Prepare(use);
        }
        catch (FormulaEvaluationException error)
        {
            _log.LogError(error, "[Cast] {Caster} cast {Spell} ({Id}), whose formula failed: nothing happened",
                caster.Name, spell.Name, spell.Id.Value);
            return SkillResult.Failed(BrokenSpell);
        }

        caster.UseMana(spell.ManaCost);
        var outcome = prepared.Apply();
        var messages = outcome.Messages.ToList();
        if (caster.TryImprove(spell.Id))
        {
            messages.Add(new SkillMessage(
                SkillMessageTarget.Actor, "Your proficiency in $t has improved!", Text: spell.Name));
        }

        return SkillResult.Succeeded(messages.ToArray()) with { Effect = outcome };
    }
}
