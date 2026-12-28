using EliteMud.Application.Skills;
using EliteMud.Application.Stats;
using EliteMud.Application.World;
using EliteMud.Game;

namespace EliteMud.Application.Combat;

/// <summary>
/// Legacy hit() up to its damage() call (fight.c:1380–1490), for players and mobs alike: whether a melee attack
/// lands, and how much it does before the victim's dodge or parry (<see cref="CombatCalculator.DefendAgainstMelee"/>).
/// Every stat is the effective one: base, spells and gear (#78).
/// </summary>
public sealed class MeleeRoll
{
    private readonly CombatCalculator _calculator;
    private readonly EffectiveStats _stats;

    public MeleeRoll(CombatCalculator calculator, EffectiveStats stats)
    {
        _stats = stats;
        _calculator = calculator;
    }

    /// <summary>
    /// Whether the attacker is too winded to attack (legacy hit(), fight.c:1162): out of movement, the attack doesn't
    /// happen at all, not even as a miss, and one time in four they pant for breath. Null when they can attack;
    /// otherwise the messages to show, often none. Only players have movement.
    /// </summary>
    public IReadOnlyList<SkillMessage>? Winded(ICombatant attacker)
    {
        if (attacker is not PlayerState { Movement: < 1 })
        {
            return null;
        }

        return _calculator.RollDice(1, 4) == 1 // legacy !number(0, 3)
            ? new[]
            {
                new SkillMessage(SkillMessageTarget.Actor, "You pant for breath..."),
                new SkillMessage(SkillMessageTarget.Others, "$n pants for breath.")
            }
            : Array.Empty<SkillMessage>();
    }

    /// <summary>
    /// The blow a mob gives this time, drawn from its list; its first when the line is a spell, which no mob casts yet.
    /// With one line or none there is nothing to draw, so no die is rolled. Null for a player, whose blow is their
    /// weapon's. Legacy: hit(), fight.c:1300
    /// </summary>
    public MobAttack.Blow? DrawBlow(ICombatant attacker)
    {
        if (attacker is not MobInstance { Definition: var mob })
        {
            return null;
        }

        var drawn = mob.Draw(mob.Attacks.Count > 1 ? _calculator.RollDice(1, 100) : 1);
        return drawn as MobAttack.Blow ?? mob.FirstBlow;
    }

    /// <summary>
    /// The to-hit roll (legacy hit(), fight.c:1380–1420), for any attacker and victim (#48). A player swinging a
    /// weapon spends weight / 8 movement on it, hit or miss.
    /// </summary>
    /// <param name="offHand">The dual-wield attack, which swings the held weapon</param>
    public bool Hits(ICombatant attacker, ICombatant victim, bool offHand = false)
    {
        Swing(attacker, offHand);
        return Lands(attacker, victim);
    }

    /// <summary>The movement a blow costs, hit or miss: a player's, by the weight of their weapon.</summary>
    /// <param name="offHand">The dual-wield attack, which swings the held weapon</param>
    public void Swing(ICombatant attacker, bool offHand = false)
    {
        if (attacker is PlayerState player && Weapon(player, offHand) is { } weapon)
        {
            player.Movement = (short)Math.Max(0, player.Movement - weapon.Definition.Weight / 8);
        }
    }

    /// <summary>The roll of <see cref="Hits"/> on its own, which costs nothing.</summary>
    public bool Lands(ICombatant attacker, ICombatant victim) =>
        _calculator.AttackHits(
            _stats.Thac0(attacker),
            _stats.Read<ToHit>(attacker).Value,
            _stats.Read<ArmorClass>(victim).Value,
            _stats.Read<Dexterity>(victim).Value,
            victimAwake: victim.Position > Position.Sleeping,
            victimOutOfMovement: victim is PlayerState { Movement: < 1 });

    /// <summary>
    /// The damage of a melee hit that lands: strength bonus and damroll, then the wielded weapon's dice and effects
    /// (bless, evil, flame) and, for a mob, its blow's dice too; bare-handed, a mob's blow's dice or a player's 0–2.
    /// Then more against a victim who isn't on their feet, and at least 1 (legacy MAX(1, dam)). A dodge or a parry is no
    /// part of it.
    /// </summary>
    /// <param name="offHand">The dual-wield attack, which swings the held weapon</param>
    /// <param name="blow">The blow a mob gives: its first unless given. A player has none.</param>
    public int Damage(ICombatant attacker, ICombatant victim, bool offHand = false, MobAttack.Blow? blow = null)
    {
        // A long, since a blow's dice alone can come to the most an int can hold
        var damage = (long)StrengthDamage(attacker) + _stats.Read<Damroll>(attacker).Value;

        var weapon = Weapon(attacker, offHand);
        var weaponDetails = weapon?.Definition.Details?.Weapon;
        if (weapon != null && weaponDetails != null)
        {
            damage += _calculator.RollDice(weaponDetails.DiceCount, weaponDetails.DiceSides);
            damage += _calculator.ApplyWeaponEffects(weapon.Definition.Flags, victim);
            // Legacy fight.c:1466: the flames burn unless the victim makes a physical save
            if (weapon.Definition.Flags.Contains("Flame") && !_stats.Saves(victim, new SavingThrow<SavingPhysical>()))
            {
                damage += _calculator.RollDice(3, 6);
            }
        }

        if (BlowOf(attacker, blow) is { Dice: var dice })
        {
            damage += (long)_calculator.RollDice(dice.Count, dice.Sides) + dice.Bonus; // with or without a weapon
        }
        else if (weaponDetails is null)
        {
            damage += _calculator.RollDice(1, 3) - 1; // legacy number(0, 2)
        }

        var withinReason = (int)Math.Clamp(damage, 0, MostDamage);
        return Math.Max(1, _calculator.CalculateDamageWithPositionMultiplier(withinReason, victim.Position));
    }

    /// <summary>
    /// Far above the 500 any hit is capped at in the end, and small enough that the victim's position and a dodge or
    /// parry can work with it without going past an int.
    /// </summary>
    private const int MostDamage = 1_000_000;

    private static MobAttack.Blow? BlowOf(ICombatant attacker, MobAttack.Blow? given) =>
        attacker is MobInstance mob ? given ?? mob.Definition.FirstBlow : null;

    /// <summary>Legacy str_app[STRENGTH_APPLY_INDEX(ch)].todam.</summary>
    private int StrengthDamage(ICombatant combatant) =>
        StrengthApply.ToDamage(_stats.Read<Strength>(combatant).Value, _stats.StrengthAdd(combatant));

    /// <summary>
    /// What kind of blow an attack is: a player's is their weapon's, and a hit with bare hands. A mob's is its own, with
    /// or without a weapon: legacy takes a mob's word from its attack, never from its weapon.
    /// </summary>
    /// <param name="offHand">The dual-wield attack, which swings the held weapon</param>
    /// <param name="blow">The blow a mob gives, the same as for <see cref="Damage"/></param>
    public static DamageType BlowType(ICombatant attacker, bool offHand = false, MobAttack.Blow? blow = null) =>
        BlowOf(attacker, blow)?.DamageType
        ?? Weapon(attacker, offHand)?.Definition.Details?.Weapon?.DamageType
        ?? DamageType.Hit;

    /// <summary>
    /// The weapon an attack swings (legacy hit(), fight.c:1244): for the dual-wield attack the held item if it's a
    /// weapon, otherwise the wielded one, in one hand or both. Null bare-handed, or when the item isn't a weapon.
    /// </summary>
    private static ObjectInstance? Weapon(ICombatant attacker, bool offHand) =>
        offHand && OffHandWeapon(attacker) is { } held ? held : attacker.WieldedWeapon();

    /// <summary>The weapon in the off hand, or null when it is empty or holds something else, such as a torch.</summary>
    public static ObjectInstance? OffHandWeapon(ICombatant attacker) =>
        attacker.Equipment.GetValueOrDefault(EquipmentSlot.Hold) is { } held && held.IsWeapon() ? held : null;
}
