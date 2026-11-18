namespace EliteMud.Data;

/// <summary>
/// The folder the game runs from: it holds <c>content/</c> and <c>elitemud.db</c>. Found by walking up from a start
/// folder, so the game server and the API use the same database wherever they are started from.
/// </summary>
public static class GameFolder
{
    public const string DatabaseFileName = "elitemud.db";

    /// <summary>
    /// The nearest folder at or above <paramref name="startDirectory"/> that has a <c>content/</c> folder, or
    /// <paramref name="startDirectory"/> itself when none does.
    /// </summary>
    public static string Find(string startDirectory)
    {
        for (var directory = new DirectoryInfo(startDirectory); directory is not null; directory = directory.Parent)
        {
            if (Directory.Exists(Path.Combine(directory.FullName, "content")))
            {
                return directory.FullName;
            }
        }

        return startDirectory;
    }

    public static string DatabasePath(string startDirectory) => Path.Combine(Find(startDirectory), DatabaseFileName);
}
