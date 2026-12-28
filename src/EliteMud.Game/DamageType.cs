namespace EliteMud.Game;

/// <summary>
/// What kind of blow it is: from a weapon, from bare hands, or from a mob's own claws and teeth. It knows its words, what
/// everyone reads when it kills and when it misses, and what it can do. How hard any other blow was is
/// <c>CombatMessageFormatter</c>'s, and what it does to someone is theirs. Content names it ("slash"); legacy's numbers are
/// known only by the legacy import. A new type is written here and nowhere else, with all its texts
/// (docs/intents/51-damage-type.md, docs/intents/63-deaths-and-misses-read-as-legacy.md).
/// </summary>
public sealed class DamageType
{
    private static readonly List<DamageType> Known = []; // first in the class: every type below adds itself

    // Before the types that use them
    private static readonly SeenTexts PierceKill = KillTexts(
        "You pierce $N where it hurts most, spilling $S blood and life.",
        "$n pierces you where it hurt most, killing you.",
        "$n pierces $N, spilling $S blood and life.");

    private static readonly SeenTexts PierceMiss = MissTexts(
        "Your badly aimed pierce misses $N.",
        "$n misses you with $s slow pierce.",
        "$n misses $N with $s badly aimed pierce.");

    public static readonly DamageType Hit = new("hit", "hit", "hits",
        KillTexts(
            "You hit $N hard -- too hard it seems.",
            "You get hit with such force that your soul is rendered useless.",
            "$n kills $N with $s hit."),
        MissTexts(
            "You miss $N by miles with your hit.",
            "$n tries to hit you but misses.",
            "$n clumsily misses $N with $s hit."));

    public static readonly DamageType Whip = new("whip", "whip", "whips",
        KillTexts(
            "You whip $N, ripping out $S throat.",
            "$n whips at you, ripping out your throat.",
            "$n whips $N, ripping $S throat out."),
        MissTexts(
            "Your whipping is slow and too badly aimed, missing $N.",
            "$n tries to whip you but misses.",
            "$n misses $s attempt to whip $N."));

    public static readonly DamageType Slash = new("slash", "slash", "slashes",
        KillTexts(
            "You disembowel $N with your slash, spreading $S guts all over the place.",
            "$n disembowels you with a cruel slash.  You can't keep your guts in.",
            "$n disembowels $N with a powerful slash, sending some guts your way."),
        MissTexts(
            "Your slash misses $N and you nearly cut off your own leg.",
            "$n waves $s weapon like a feather duster, missing you entirely.",
            "$n misses $N with a slash, nearly hitting you."));

    public static readonly DamageType Crush = new("crush", "crush", "crushes",
        KillTexts(
            "You crush $N, sending parts everywhere.",
            "$n crushes your head, brain, and anything else you might have.",
            "$n crushes $N into bits and pieces."),
        MissTexts(
            "You try to crush $N but miss.",
            "$n is trying to crush you with a blow, but misses.",
            "$n misses $N with a crushing blow."));

    public static readonly DamageType Pound = new("pound", "pound", "pounds",
        KillTexts(
            "You pound the life juices out of $N!",
            "$n pounds you until you look like a potato -- mashed and dead.",
            "$n pounds $N wickedly, spreading $S life juices all over the place."),
        MissTexts(
            "You miss $N and almost lose the little balance you have left.",
            "$n misses you with $s slow pound.",
            "$n misses $N with $s slow pound."));

    public static readonly DamageType Blast = new("blast", "blast", "blasts",
        KillTexts(
            "You destroy $N with your mighty blast, leaving a charred corpse.",
            "You feel wounded -- too wounded -- you die...",
            "$N lies suffering on the ground until no blood is left in $S body."),
        MissTexts(
            "You blast at $N, but miss.",
            "$n blasts at you, but misses.",
            "$n's blast flies just wide of $N."));

    /// <summary>
    /// Legacy's TYPE_PIERCE, the only one that can backstab (act.offensive.c:225). Easy to mix up: a mob's resists list
    /// calls this one WeaponPierce, not the type below, which reads the same.
    /// </summary>
    public static readonly DamageType Stab =
        new("stab", "pierce", "pierces", PierceKill, PierceMiss) { CanBackstab = true };

    /// <summary>Pierces, but is no good for a backstab: WeaponNoBsPierce in a mob's resists list.</summary>
    public static readonly DamageType Pierce = new("pierce", "pierce", "pierces", PierceKill, PierceMiss);

    public static readonly DamageType Claw = new("claw", "claw", "claws",
        KillTexts(
            "You tear away $N face, body and life.", // without "'s", as legacy has it
            "$n claws at your face.  Ahhh darkness.",
            "$n claws at $N, sending pieces flying."),
        MissTexts(
            "You try to claw at $N but misses.",
            "$n misses you with $s sharp claws.",
            "$n misses $N with $s deadly claws."));

    public static readonly DamageType Bite = new("bite", "bite", "bites",
        KillTexts(
            "You snap your teeth at $N's neck, breaking it.",
            "$n lunges at you and snaps $s teeth into your throat.",
            "$n bites off $N's head."),
        MissTexts(
            "You bite empty air as you miss $N.",
            "$n snaps $s teeth after you, but misses.",
            "$n tries to bite $N hard, but misses."));

    public static readonly DamageType Sting = new("sting", "sting", "stings",
        KillTexts(
            "Your sting is too much for $N.  $E is dead.",
            "$n stings you hard, sending you to death.",
            "$n stings $N wickedly, killing $M."),
        MissTexts(
            "Your badly aimed sting misses $N.",
            "$n tries to sting you but misses.",
            "$n misses $N with a sting."));

    private DamageType(string name, string verb, string verbPlural, SeenTexts kill, SeenTexts miss)
    {
        Name = name;
        Verb = verb;
        VerbPlural = verbPlural;
        Kill = kill;
        Miss = miss;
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

    /// <summary>What is read of a blow that kills, as act() templates with their colors (legacy lib/misc/messages).</summary>
    public SeenTexts Kill { get; }

    /// <summary>What is read of a blow that misses, as act() templates with their colors (legacy lib/misc/messages).</summary>
    public SeenTexts Miss { get; }

    /// <summary>Whether a weapon of this type can be used for a backstab.</summary>
    public bool CanBackstab { get; private init; }

    /// <summary>The type with that name, in upper or lower case; null when there is none.</summary>
    public static DamageType? Find(string name) =>
        Known.Find(type => type.Name.Equals(name, StringComparison.OrdinalIgnoreCase));

    public override string ToString() => Name;

    /// <summary>Yellow for the attacker, red for the victim, no color for the room.</summary>
    private static SeenTexts KillTexts(string attacker, string victim, string room) =>
        new([$"#y{attacker}#N"], [$"#r{victim}#N"], [room]);

    /// <summary>Green for the victim, no color for the others.</summary>
    private static SeenTexts MissTexts(string attacker, string victim, string room) =>
        new([attacker], [$"#g{victim}#N"], [room]);
}
