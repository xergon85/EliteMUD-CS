namespace EliteMud.Game;

/// <summary>
/// One line in a mob's list of attacks, each what it really is. One line is drawn when the mob gives a blow
/// (<see cref="MobDefinition.Draw"/>). Skills are no attacks: see <see cref="Trigger"/>. Legacy:
/// ch->mob_specials.attacks[]
/// </summary>
public abstract record MobAttack
{
    private MobAttack()
    {
    }

    /// <summary>How many of the 100 rolls draw it.</summary>
    public abstract int Chance { get; init; }

    /// <summary>A blow of the mob's own, such as a bite: its word and its dice always go together.</summary>
    public sealed record Blow(int Chance, DamageType DamageType, Dice Dice) : MobAttack;

    /// <summary>A spell ("Attack_28"). No mob casts one yet, so its numbers are only kept.</summary>
    public sealed record CastSpell(int Chance, SpellId Spell, SpellNumbers Numbers) : MobAttack;

    /// <summary>
    /// What legacy wrote beside a spell, exactly as written: the "dice" are other numbers there, such as "1d0+75", and
    /// not all can be rolled.
    /// </summary>
    public sealed record SpellNumbers(int? DamageType, string? Dice);
}
