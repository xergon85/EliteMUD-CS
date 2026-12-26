namespace EliteMud.Game;

/// <summary>
/// What kind of blow it is: from a weapon, from bare hands, or later from a mob's own claws and teeth (#34). It knows
/// its words and what it can do; how hard the blow was and who reads it is <c>CombatMessageFormatter</c>'s, and what it
/// does to someone is theirs. Content names it ("slash"); legacy's numbers are known only by the legacy import. A new
/// type is one line here (docs/intents/51-damage-type.md).
/// </summary>
public sealed class DamageType
{
    private static readonly List<DamageType> Known = []; // first in the class: every type below adds itself

    public static readonly DamageType Hit = new("hit", "hit", "hits");
    public static readonly DamageType Whip = new("whip", "whip", "whips");
    public static readonly DamageType Slash = new("slash", "slash", "slashes");
    public static readonly DamageType Crush = new("crush", "crush", "crushes");
    public static readonly DamageType Pound = new("pound", "pound", "pounds");
    public static readonly DamageType Blast = new("blast", "blast", "blasts");

    /// <summary>
    /// Legacy's TYPE_PIERCE, the only one that can backstab (act.offensive.c:225). Easy to mix up: a mob's resists list
    /// calls this one WeaponPierce, not the type below, which reads the same.
    /// </summary>
    public static readonly DamageType Stab = new("stab", "pierce", "pierces") { CanBackstab = true };

    /// <summary>Pierces, but is no good for a backstab: WeaponNoBsPierce in a mob's resists list.</summary>
    public static readonly DamageType Pierce = new("pierce", "pierce", "pierces");

    public static readonly DamageType Claw = new("claw", "claw", "claws");
    public static readonly DamageType Bite = new("bite", "bite", "bites");
    public static readonly DamageType Sting = new("sting", "sting", "stings");

    private DamageType(string name, string verb, string verbPlural)
    {
        Name = name;
        Verb = verb;
        VerbPlural = verbPlural;
        Known.Add(this);
    }

    /// <summary>Every type there is.</summary>
    public static IReadOnlyList<DamageType> All { get; } = Known.AsReadOnly();

    /// <summary>What content calls it.</summary>
    public string Name { get; }

    /// <summary>As in "You slash the troll" and "with your slash" (legacy #w).</summary>
    public string Verb { get; }

    /// <summary>As in "Thor slashes the troll" (legacy #W).</summary>
    public string VerbPlural { get; }

    /// <summary>Whether a weapon of this type can be used for a backstab.</summary>
    public bool CanBackstab { get; private init; }

    /// <summary>The type with that name, in upper or lower case; null when there is none.</summary>
    public static DamageType? Find(string name) =>
        Known.Find(type => type.Name.Equals(name, StringComparison.OrdinalIgnoreCase));

    public override string ToString() => Name;
}
