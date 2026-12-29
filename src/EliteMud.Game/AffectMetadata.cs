using System.Text.Json;

namespace EliteMud.Game;

/// <summary>An affect as its file under content/rules/affects writes it, before its modifiers are read.</summary>
/// <param name="Id">Its number, which a save keeps: affects have numbers of their own, beside spells' and skills'</param>
/// <param name="Slug">What an effect names it by</param>
/// <param name="Source">Where it is written</param>
public sealed record AffectMetadata(int Id, string Slug, string Name, ContentSource Source)
{
    /// <summary>Whether whoever has it is blind.</summary>
    public bool Blinds { get; init; }

    /// <summary>What the one it was on reads when it ends; null for nothing.</summary>
    public string? WearOff { get; init; }

    /// <summary>What it changes, as JSON; null when it isn't written.</summary>
    public JsonElement? Modifiers { get; init; }

    /// <summary>The name of <see cref="Modifiers"/> as the file spells it.</summary>
    public string ModifiersAt { get; init; } = "modifiers";
}

/// <summary>What an affect's file says it is, as far as it can be read, also when the file has a mistake.</summary>
public sealed record AffectIdentity(int? Id, string? Slug, string? Name);
