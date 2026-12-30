namespace EliteMud.Application.Commands.Shared;

/// <summary>"a" or "an" before a keyword or what someone typed. A short description brings its own.</summary>
public static class Article
{
    /// <summary>Legacy: the SANA and AN macros</summary>
    public static string Before(string word) =>
        word.Length > 0 && "aeiou".Contains(char.ToLowerInvariant(word[0])) ? "an" : "a";
}
