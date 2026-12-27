namespace EliteMud.Game;

/// <summary>
/// One skill or spell someone knows, wherever that is written: a player's row in the database, or a mob's class and file.
/// </summary>
/// <param name="Proficiency">How well, 0 to 100</param>
/// <param name="ImprovedAt">When it last improved (UTC); null if it never did, as for every mob</param>
public readonly record struct KnownAbility(AbilityId Ability, byte Proficiency, DateTime? ImprovedAt = null);
