namespace EliteMud.Game;

/// <summary>
/// A spell by its legacy number (spells.h), which players type (<c>cast 32</c>) and saves hold. A character keeps a spell
/// it knows by this number, whether or not the content defines the spell.
/// </summary>
public readonly record struct SpellId(int Value);
