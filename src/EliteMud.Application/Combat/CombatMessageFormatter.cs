using EliteMud.Game;

namespace EliteMud.Application.Combat;

/// <summary>
/// Says how hard a blow was, by how much of the victim's hit points it took. What a miss and a killing blow read is the
/// blow's own (<see cref="DamageType"/>).
/// Based on legacy EliteMUD fight.c message system.
/// </summary>
public static class CombatMessageFormatter
{
    // Combat damage messages (from legacy fight.c:665-721)
    // Based on percentage of victim's max HP
    // The gaps $w and $W are the blow's word, "slash" and "slashes" (legacy #w and #W, which are colors here)
    // Color codes: #r=bright red (attacker), #R=dark red (victim), #N=normal
    // Legacy used �1R (dark red), �1r (bright red)
    private static readonly (string ToRoom, string ToChar, string ToVict)[] DamageMessages = new[]
    {
        // 0: < 1% of max HP
        ("$n barely $W $N.",
         "#rYou barely $w $N.#N",
         "#R$n barely $W you.#N"),

        // 1: 1-2% of max HP ($e is "they", so the victim reads "as they slash you")
        ("$n scratches $N with $s $w.",
         "#rYou scratch $N as you $w $M.#N",
         "#R$n scratches you as $e $w you.#N"),

        // 2: 2-3% of max HP
        ("$n $W $N.",
         "#rYou $w $N.#N",
         "#R$n $W you.#N"),

        // 3: 3-5% of max HP
        ("$n $W $N hard.",
         "#rYou $w $N hard.#N",
         "#R$n $W you hard.#N"),

        // 4: 5-8% of max HP
        ("$n $W $N very hard.",
         "#rYou $w $N very hard.#N",
         "#R$n $W you very hard.#N"),

        // 5: 8-13% of max HP
        ("$n $W $N extremely hard.",
         "#rYou $w $N extremely hard.#N",
         "#R$n $W you extremely hard.#N"),

        // 6: 13-21% of max HP
        ("$n massacres $N to small fragments with $s $w.",
         "#rYou massacre $N to small fragments with your $w.#N",
         "#R$n massacres you to small fragments with $s $w.#N"),

        // 7: 21-34% of max HP
        ("$n obliterates $N with $s deadly $w!",
         "#rYou obliterate $N with your deadly $w!#N",
         "#R$n obliterates you with $s deadly $w!#N"),

        // 8: 34-55% of max HP
        ("$n ANNIHILATES $N with $s wicked $w!!",
         "#rYou ANNIHILATE $N with your wicked $w!!#N",
         "#R$n ANNIHILATES you with $s wicked $w!!#N"),

        // 9: 55-89% of max HP
        ("$n ATOMIZES $N with $s cruel $w!!!",
         "#rYou ATOMIZE $N with your cruel $w!!!#N",
         "#R$n ATOMIZES you with $s cruel $w!!!#N"),

        // 10: >= 89% of max HP (legacy's attacker reads "your mindblowing #W", the plural: a slip)
        ("$n PAINTS THE WALLS WITH $N's head with $s mindblowing $w!!!",
         "#rYou PAINT THE WALLS with $N's head with your mindblowing $w!!!#N",
         "#R$n PAINTS THE WALLS with your head with $s mindblowing $w!!!#N")
    };

    /// <summary>
    /// Format a combat message based on damage dealt as percentage of victim's max HP.
    /// Legacy: dam_message() in fight.c:658-777
    /// </summary>
    /// <param name="attackerName">Name of the attacker</param>
    /// <param name="victimName">Name of the victim</param>
    /// <param name="damage">Damage dealt, at least 1</param>
    /// <param name="victimMaxHp">Victim's maximum HP</param>
    /// <param name="blow">What kind of blow it was, for its word</param>
    /// <param name="perspective">Message perspective (ToChar, ToVict, ToRoom)</param>
    /// <returns>Formatted combat message</returns>
    public static string FormatCombatMessage(
        string attackerName,
        string victimName,
        int damage,
        int victimMaxHp,
        DamageType blow,
        MessagePerspective perspective)
    {
        // Trim names to remove legacy leading/trailing whitespace and newlines
        attackerName = attackerName.Trim();
        victimName = victimName.Trim();

        // Calculate damage as percentage of victim's max HP
        int percent = damage * 100 / Math.Max(1, victimMaxHp);

        // Determine message index based on damage percentage (legacy logic from fight.c:729-743)
        int msgIndex;
        if (percent < 1)        msgIndex = 0;   // Barely
        else if (percent < 2)   msgIndex = 1;   // Scratch
        else if (percent < 3)   msgIndex = 2;   // Normal hit
        else if (percent < 5)   msgIndex = 3;   // Hard
        else if (percent < 8)   msgIndex = 4;   // Very hard
        else if (percent < 13)  msgIndex = 5;   // Extremely hard
        else if (percent < 21)  msgIndex = 6;   // Massacre
        else if (percent < 34)  msgIndex = 7;   // Obliterate
        else if (percent < 55)  msgIndex = 8;   // Annihilate
        else if (percent < 89)  msgIndex = 9;   // Atomize
        else                    msgIndex = 10;  // Paint the walls

        // Get the message template based on perspective
        string template = perspective switch
        {
            MessagePerspective.ToChar => DamageMessages[msgIndex].ToChar,
            MessagePerspective.ToVict => DamageMessages[msgIndex].ToVict,
            MessagePerspective.ToRoom => DamageMessages[msgIndex].ToRoom,
            _ => throw new ArgumentOutOfRangeException(nameof(perspective))
        };

        // Replace substitution codes (legacy act() function from comm.c)
        // $n = attacker's name
        // $N = victim's name
        // $e = "they" (attacker)
        // $M = "them" (victim)
        // $s = "their" (attacker)
        // $w, $W = the blow's word, "slash" and "slashes"; first, so a name can't hold a gap
        string message = template.Replace("$w", blow.Verb).Replace("$W", blow.VerbPlural);

        if (perspective == MessagePerspective.ToChar)
        {
            message = message.Replace("$N", victimName);
            message = message.Replace("$M", "them");
        }
        else if (perspective == MessagePerspective.ToVict)
        {
            message = message.Replace("$n", attackerName);
            message = message.Replace("$s", "their");
            message = message.Replace("$e", "they");
        }
        else // ToRoom
        {
            message = message.Replace("$n", attackerName);
            message = message.Replace("$N", victimName);
            message = message.Replace("$s", "their");
        }

        return message;
    }
}
