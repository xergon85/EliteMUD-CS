using EliteMud.Game;

namespace EliteMud.Application.World.Validation;

/// <summary>
/// The mob classes of the content, found by what a mob's file writes: "MagicUser" is the class magic-user.
/// </summary>
public sealed class MobClasses
{
    public const string UnknownClass = "Unknown mob class";

    private readonly Dictionary<string, MobClass?> _byWritten = new(StringComparer.Ordinal);
    private readonly MobClass? _normal;

    /// <param name="leftOut">
    /// Ids of classes that should be there but can't be read. That is told once, at the class's file, and not at every mob
    /// of it.
    /// </param>
    public MobClasses(IReadOnlyCollection<MobClass> classes, IEnumerable<string>? leftOut = null)
    {
        foreach (var mobClass in classes)
        {
            _byWritten[Key(mobClass.Id)] = mobClass;
        }

        foreach (var id in leftOut ?? [])
        {
            _byWritten.TryAdd(Key(id), null);
        }

        _normal = _byWritten.GetValueOrDefault(MobClass.Normal);
        All = classes;
    }

    public IReadOnlyCollection<MobClass> All { get; }

    /// <summary>
    /// The class a mob's file names. A mob without one is normal, and so is one whose class isn't there, with a warning.
    /// </summary>
    /// <param name="location">The file, mob and field, such as "..., mob 9903 (the horse), Class"</param>
    /// <returns>Null when the content has no class for it, not even normal</returns>
    public MobClass? Find(string location, string? written, ICollection<ContentFinding> findings)
    {
        // A content folder without mob classes says so once, where they are read
        if (string.IsNullOrWhiteSpace(written) || All.Count == 0)
        {
            return _normal;
        }

        if (_byWritten.TryGetValue(Key(written), out var found))
        {
            return found ?? _normal;
        }

        findings.Add(new ContentFinding(ContentSeverity.Warning, UnknownClass, location,
            $"'{written}' is not a mob class{ClosestName.Suggestion(written, All.Select(known => known.Id))}; " +
            $"the mob gets the skills of '{MobClass.Normal}'"));
        return _normal;
    }

    /// <summary>
    /// What a class is found by: upper and lower case and hyphens don't matter, so magic-user and MagicUser are one class.
    /// </summary>
    public static string Key(string written) => written.Replace("-", "").ToLowerInvariant();
}
