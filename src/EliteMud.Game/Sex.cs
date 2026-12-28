namespace EliteMud.Game;

/// <summary>
/// The sex of a player or a mob. It knows its words, so a text asks it for the word and never which one it is. Zone files
/// and saved characters name it ("Female"); legacy's numbers are known only by the legacy import
/// (docs/intents/64-sex-is-a-type.md).
/// </summary>
public sealed class Sex
{
    private static readonly List<Sex> Known = []; // first in the class: every one below adds itself

    public static readonly Sex Male = new("Male", "he", "him", "his");
    public static readonly Sex Female = new("Female", "she", "her", "her");
    public static readonly Sex Neutral = new("Neutral", "it", "it", "its");

    private Sex(string name, string subject, string @object, string possessive)
    {
        Name = name;
        Subject = subject;
        Object = @object;
        Possessive = possessive;
        Known.Add(this);
    }

    /// <summary>Every one there is.</summary>
    public static IReadOnlyList<Sex> All { get; } = Known.AsReadOnly();

    /// <summary>What zone files and saved characters call it.</summary>
    public string Name { get; }

    /// <summary>As in "he is dead" (legacy $e and $E, HSSH).</summary>
    public string Subject { get; }

    /// <summary>As in "killing him" (legacy $m and $M, HMHR).</summary>
    public string Object { get; }

    /// <summary>As in "his feet" (legacy $s and $S, HSHR).</summary>
    public string Possessive { get; }

    /// <summary>The one with that name, in upper or lower case; null when there is none.</summary>
    public static Sex? Find(string name) =>
        Known.Find(sex => sex.Name.Equals(name, StringComparison.OrdinalIgnoreCase));

    public override string ToString() => Name;
}
