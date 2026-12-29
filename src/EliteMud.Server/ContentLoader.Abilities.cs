using System.Text.Json;
using EliteMud.Application.Skills;
using EliteMud.Application.Spells;
using EliteMud.Application.World.Validation;
using EliteMud.Game;

namespace EliteMud.Server;

internal static partial class ContentLoader
{
    /// <summary>Two abilities, of one kind or of both, that share a number, slug or name: the server doesn't start.</summary>
    internal const string AbilityClash = "Abilities clash";

    /// <summary>
    /// What a skill or spell file says it is, as far as it can be read, and where. A file left out for another mistake
    /// still claims it.
    /// </summary>
    internal sealed record AbilityFileIdentity(
        int? Id, string? Slug, string? Name, AbilityStatus? Status, string Kind, string File,
        string IdAt, string SlugAt, string NameAt)
    {
        /// <summary>The word a skill's file asks for, to be typed by; null for none.</summary>
        public CommandWord? Command { get; init; }

        /// <summary>
        /// The slug as it stands in the file. A file of another version has it too, but doesn't claim it as its
        /// <see cref="Slug"/>, so it clashes with nobody.
        /// </summary>
        public string? WrittenSlug { get; init; } = Slug;

        public AbilityIdentity<TId> ToEntry<TId>(TId id) where TId : struct =>
            new(id, Slug!, Name!, Status!.Value) { Command = Command };
    }

    private static AbilityFileIdentity ReadVersionedIdentity(
        JsonFields fields, string file, string kind, bool versionAccepted)
    {
        if (versionAccepted)
        {
            return ReadAbilityIdentity(fields, file, kind);
        }

        return new AbilityFileIdentity(
            fields.AbilityId(report: false), null, null, null, kind, file, fields.At("id"), "slug", "name")
        {
            WrittenSlug = fields.WrittenSlug()
        };
    }

    private static AbilityFileIdentity ReadAbilityIdentity(JsonFields fields, string file, string kind)
    {
        var claimedId = fields.AbilityId(report: true);
        var slug = fields.AbilitySlug(kind);
        var name = fields.Text("name");
        var writtenStatus = fields.Text("status");
        if (fields.Kind("name") is JsonValueKind.Undefined or JsonValueKind.Null ||
            name is not null && string.IsNullOrWhiteSpace(name))
        {
            fields.Error(fields.At("name"), $"a {kind} needs a nonblank name");
        }

        AbilityStatus? status = writtenStatus switch
        {
            "active" => AbilityStatus.Active,
            "planned" => AbilityStatus.Planned,
            "disabled" => AbilityStatus.Disabled,
            _ => null
        };
        if (status is null &&
            (fields.Kind("status") is JsonValueKind.Undefined or JsonValueKind.Null || writtenStatus is not null))
        {
            fields.Error(fields.At("status"), "status must be active, planned or disabled");
        }

        return new AbilityFileIdentity(claimedId, slug, name, status, kind, file,
            fields.At("id"), fields.At("slug"), fields.At("name"));
    }

    /// <summary>
    /// The files of one kind that share an id or a slug, which its catalog can hold once. None of them is loaded, so
    /// --validate can go on; <see cref="AbilityClashes"/> tells them, and startup stops.
    /// </summary>
    private static HashSet<string> RepeatedFiles(IReadOnlyList<AbilityFileIdentity> claims)
    {
        var sameId = claims.Where(claim => claim.Id is >= 1)
            .GroupBy(claim => claim.Id!.Value)
            .Where(group => group.Count() > 1)
            .SelectMany(group => group);
        var sameSlug = claims.Where(claim => !string.IsNullOrWhiteSpace(claim.Slug))
            .GroupBy(claim => claim.Slug!, StringComparer.Ordinal)
            .Where(group => group.Count() > 1)
            .SelectMany(group => group);
        return sameId.Concat(sameSlug).Select(claim => claim.File).ToHashSet(StringComparer.Ordinal);
    }

    /// <summary>
    /// Every skill or spell file that something typed would find beside another: they share a number, slug or name,
    /// whatever the case, or one's name is another's slug. Each file is told once for each text it shares, at the first
    /// field that has it. An ability's own name and slug may be the same.
    /// </summary>
    internal static IReadOnlyList<ContentFinding> AbilityClashes(IEnumerable<AbilityFileIdentity> claims) =>
        claims
            .SelectMany(claim => Typed(claim)
                .DistinctBy(typed => typed.Text, StringComparer.OrdinalIgnoreCase)
                .Select(typed => (Claim: claim, typed.Text, typed.At, typed.Written)))
            .GroupBy(typed => typed.Text, StringComparer.OrdinalIgnoreCase)
            .Select(group => group.ToArray())
            .Where(group => group.Length > 1)
            .SelectMany(group => group.Select(typed => Clash(typed.Claim, typed.At, typed.Written,
                group.Select(other => other.Claim.File).Where(file => file != typed.Claim.File).ToArray())))
            .ToList();

    private static IEnumerable<(string Text, string At, string Written)> Typed(AbilityFileIdentity claim)
    {
        var texts = AbilityLookup.Texts(claim.Id, claim.Slug, claim.Name);
        var places = new[] { claim.IdAt, claim.SlugAt, claim.NameAt };
        for (var field = 0; field < places.Length; field++)
        {
            if (texts[field] is { } text)
            {
                yield return (text, places[field], field == 0 ? text : $"'{text}'");
            }
        }
    }

    private static ContentFinding Clash(AbilityFileIdentity claim, string at, string written, string[] others)
    {
        var where = string.Join(", ", others.Take(3)) + (others.Length > 3 ? $" and {others.Length - 3} more" : "");
        var message = $"is {written}, as at {where}; " +
                      "the server doesn't start while two abilities share a number, name or slug";
        return claim.Kind == "skill"
            ? new SkillFinding(ContentSeverity.Error, AbilityClash, claim.File, at, claim.Id, claim.Name, message)
                .ToContentFinding()
            : new SpellFinding(ContentSeverity.Error, AbilityClash, claim.File, at, claim.Id, claim.Name, message)
                .ToContentFinding();
    }
}
