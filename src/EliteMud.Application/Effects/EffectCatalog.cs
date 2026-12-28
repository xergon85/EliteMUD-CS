using EliteMud.Application.Stats;
using EliteMud.Game;
using EliteMud.Scripting;

namespace EliteMud.Application.Effects;

/// <summary>An effect from the content, bound to its handler, or every reason it can't be.</summary>
/// <param name="Hostile">Whether its kind takes an attack, bound or not; null for a kind there isn't</param>
/// <param name="ForSkillsOnly">Whether a spell can't have it</param>
public sealed record EffectBinding(
    IBoundEffect? Effect, IReadOnlyList<ContentProblem> Problems, bool? Hostile = null,
    bool ForSkillsOnly = false);

/// <summary>
/// The kinds of effect the content can name, each with its handler. The kinds the game has are added in
/// <see cref="GameEffects"/>.
/// </summary>
/// <param name="stats">The stats effects can name: the game's catalog unless given</param>
/// <exception cref="InvalidOperationException">If a stat has the key content writes for no saving throw</exception>
public sealed class EffectCatalog(FormulaEvaluator formulas, IReadOnlyList<StatInfo>? stats = null)
{
    private readonly IReadOnlyList<StatInfo> _stats = Nameable(stats ?? StatCatalog.All);

    private readonly Dictionary<string, (string Purpose, Func<SpellEffect, EffectOwner, EffectBinding> Bind)> _kinds =
        new();

    /// <summary>
    /// A kind and its handler: they must agree on the use, the concrete effect and the result. Its name, purpose and fields are
    /// read once, here, and what is checked here is what binds the content.
    /// </summary>
    /// <exception cref="InvalidOperationException">If the kind is added twice, or has a default content couldn't have</exception>
    public EffectCatalog Add<TUse, TEffect, TResult>(
        EffectKind<TUse, TEffect, TResult> kind, IEffectHandler<TUse, TEffect, TResult> handler)
        where TUse : IEffectUse
    {
        var declared = new EffectDeclaration(kind.Kind, kind.Purpose, [.. kind.Fields]);
        var defaults = FieldReader.Defaults(declared.Kind, declared.Fields, formulas, _stats);
        if (defaults.Count > 0)
        {
            throw new InvalidOperationException(
                $"Effect kind '{declared.Kind}' has a default content couldn't have: {string.Join("; ", defaults)}");
        }

        if (!_kinds.TryAdd(declared.Kind,
                (declared.Purpose, (content, owner) => kind.Bind(content, owner, declared, formulas, _stats, handler))))
        {
            throw new InvalidOperationException($"Effect kind '{declared.Kind}' is added twice.");
        }

        return this;
    }

    /// <summary>The content's effect, bound to its handler, or every reason it can't be.</summary>
    /// <param name="owner">The spell or skill it belongs to, which error messages call by its name, e.g. "meadow mend"</param>
    public EffectBinding Bind(SpellEffect content, EffectOwner owner)
    {
        if (content.Kind != null && _kinds.TryGetValue(content.Kind, out var kind))
        {
            return kind.Bind(content, owner);
        }

        var known = string.Join("; ", _kinds.Select(known => $"{known.Key}, {known.Value.Purpose}"));
        return new EffectBinding(null,
        [
            content.Kind == null
                ? new ContentProblem(content.Locate(""), $"{content.At} has no kind")
                : new ContentProblem(content.Locate("kind"),
                    $"{content.At} has unknown kind '{content.Kind}' (there is: {known})")
        ]);
    }

    /// <summary>The build refuses such a key (ESTAT010), but a list given here needn't come from it.</summary>
    private static IReadOnlyList<StatInfo> Nameable(IReadOnlyList<StatInfo> stats) =>
        stats.Any(stat => stat.Key == SavingThrowField.NoSave)
            ? throw new InvalidOperationException(
                $"A stat effects can name has the key '{SavingThrowField.NoSave}', which content writes for no saving throw.")
            : stats;
}
