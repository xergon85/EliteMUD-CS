using System.Text.Json;
using EliteMud.Game;

namespace EliteMud.Server;

internal static partial class ContentLoader
{
    private sealed record AbilityFileIdentity(
        int? Id, string? Slug, string? Name, AbilityStatus? Status, string File, string IdAt, string SlugAt)
    {
        public AbilityIdentity<TId> ToEntry<TId>(TId id) where TId : struct =>
            new(id, Slug!, Name!, Status!.Value);
    }

    private static AbilityFileIdentity ReadVersionedIdentity(
        JsonFields fields, string file, string kind, bool versionAccepted)
    {
        if (versionAccepted)
        {
            return ReadAbilityIdentity(fields, file, kind);
        }

        return new AbilityFileIdentity(fields.AbilityId(report: false), null, null, null, file, fields.At("id"), "slug");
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

        return new AbilityFileIdentity(claimedId, slug, name, status, file, fields.At("id"), fields.At("slug"));
    }

    private static HashSet<string> ConflictingAbilities(
        IEnumerable<AbilityFileIdentity> claims, string kind,
        Action<AbilityFileIdentity, string, string, string> report)
    {
        var files = new HashSet<string>(StringComparer.Ordinal);
        Check("id", claims.Where(claim => claim.Id is >= 1).GroupBy(claim => claim.Id!.Value),
            claim => claim.IdAt, id => id.ToString());
        Check("slug", claims.Where(claim => !string.IsNullOrWhiteSpace(claim.Slug))
            .GroupBy(claim => claim.Slug!, StringComparer.Ordinal), claim => claim.SlugAt, slug => $"'{slug}'");
        return files;

        void Check<T>(string field, IEnumerable<IGrouping<T, AbilityFileIdentity>> groups,
            Func<AbilityFileIdentity, string> at, Func<T, string> written)
        {
            foreach (var group in groups)
            {
                var entries = group.ToArray();
                if (entries.Length < 2)
                {
                    continue;
                }

                foreach (var entry in entries)
                {
                    var others = string.Join(", ", entries.Where(other => other != entry).Take(3).Select(other => other.File));
                    if (entries.Length > 4)
                    {
                        others += $" and {entries.Length - 4} more";
                    }

                    report(entry, at(entry), field,
                        $"is {written(group.Key)}, as at {others}; no {kind} with this {field} counts until only one has it");
                    files.Add(entry.File);
                }
            }
        }
    }
}
