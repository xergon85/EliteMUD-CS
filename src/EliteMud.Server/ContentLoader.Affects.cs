using System.Text.Json;
using EliteMud.Application.Effects;
using EliteMud.Application.World.Validation;
using EliteMud.Game;

namespace EliteMud.Server;

/// <summary>The affects read from their files, what every file says it is, and what is wrong with them.</summary>
/// <param name="Affects">Those without a mistake so far: their modifiers are checked when they are bound</param>
/// <param name="Written">What every file says it is, those with a mistake too</param>
internal sealed record AffectFiles(
    IReadOnlyList<AffectMetadata> Affects, IReadOnlyList<AffectIdentity> Written, IReadOnlyList<ContentFinding> Findings);

/// <summary>Reads one affect per file under rules/affects.</summary>
internal static partial class ContentLoader
{
    private const string AffectsTree = "rules/affects";

    /// <summary>One file: what it says it is, where it says so, and the affect, if it has no mistake.</summary>
    private sealed record AffectFile(
        string Path, AffectIdentity Identity, string IdAt, string SlugAt, AffectMetadata? Affect);

    /// <summary>A content folder without affects has none, which is no mistake.</summary>
    public static AffectFiles ReadAffects(string contentRoot)
    {
        var found = ContentDiscovery.Find(contentRoot, AffectsTree);
        var findings = found.Failures
            .Select(failure => AffectCatalog.Finding(failure.Path, "", null, null, failure.Reason)).ToList();
        var files = found.Files.Select(file => ReadAffectFile(file, findings)).OfType<AffectFile>().ToList();

        var repeated = new HashSet<string>(StringComparer.Ordinal);
        TellRepeated(files, file => file.Identity.Id?.ToString(), file => file.IdAt, repeated, findings);
        TellRepeated(files, file => file.Identity.Slug, file => file.SlugAt, repeated, findings);

        return new AffectFiles(
            files.Where(file => !repeated.Contains(file.Path)).Select(file => file.Affect).OfType<AffectMetadata>().ToList(),
            files.Select(file => file.Identity).ToList(),
            findings);
    }

    private static AffectFile? ReadAffectFile(ContentFile file, List<ContentFinding> findings)
    {
        var (document, problem) = ReadObject(file, "one affect");
        if (document is null)
        {
            findings.Add(AffectCatalog.Finding(file.Path, "", null, null, problem!));
            return null;
        }

        using (document)
        {
            var errors = new List<(string At, string Message)>();
            var fields = new JsonFields(document.RootElement, "", "an affect", (at, message) => errors.Add((at, message)));
            var affect = IsVersion1(fields, "an affect file") ? ReadAffect(fields, file.Path) : null;
            var identity = new AffectIdentity(fields.AbilityId(report: false), fields.WrittenSlug(),
                string.IsNullOrWhiteSpace(affect?.Name) ? null : affect.Name);
            findings.AddRange(errors.Select(error =>
                AffectCatalog.Finding(file.Path, error.At, identity.Id, identity.Name, error.Message)));
            return new AffectFile(
                file.Path, identity, fields.At("id"), fields.At("slug"), errors.Count == 0 ? affect : null);
        }
    }

    private static AffectMetadata ReadAffect(JsonFields fields, string file)
    {
        var id = fields.AbilityId(report: true);
        if (id < 1)
        {
            fields.Error(fields.At("id"), $"is {id}; affects are numbered from 1");
        }

        var slug = Needed("slug");
        var name = Needed("name");
        var blinds = fields.Flag("blinds") ?? false;
        var wearOff = fields.Text("wearOff");
        var modifiers = fields.Any("modifiers");
        if (modifiers is { } written && BrokenText(written, fields.At("modifiers")) is { } broken)
        {
            fields.Error(broken, BrokenTextMessage);
        }

        fields.Unknown();
        return new AffectMetadata(id ?? 0, slug, name, new ContentSource(file))
        {
            Blinds = blinds,
            WearOff = string.IsNullOrWhiteSpace(wearOff) ? null : wearOff,
            Modifiers = modifiers?.Clone(),
            ModifiersAt = fields.At("modifiers")
        };

        string Needed(string field)
        {
            var text = fields.Text(field);
            if (string.IsNullOrWhiteSpace(text) && fields.Kind(field) is JsonValueKind.Undefined or JsonValueKind.Null
                || text is not null && string.IsNullOrWhiteSpace(text))
            {
                fields.Error(fields.At(field), $"an affect needs a nonblank {field}");
            }

            return text ?? "";
        }
    }

    /// <summary>Tells each file that has what another has too, and adds them all to those left out.</summary>
    private static void TellRepeated(
        IReadOnlyList<AffectFile> files, Func<AffectFile, string?> claim, Func<AffectFile, string> at,
        HashSet<string> repeated, List<ContentFinding> findings)
    {
        foreach (var same in files.Where(file => !string.IsNullOrWhiteSpace(claim(file)))
                     .GroupBy(file => claim(file)!, StringComparer.OrdinalIgnoreCase)
                     .Where(same => same.Count() > 1))
        {
            foreach (var file in same)
            {
                var others = string.Join(", ", same.Where(other => other != file).Select(other => other.Path));
                repeated.Add(file.Path);
                findings.Add(AffectCatalog.Finding(file.Path, at(file), file.Identity.Id, file.Identity.Name,
                    $"is {claim(file)}, as at {others}; each affect needs its own"));
            }
        }
    }
}
