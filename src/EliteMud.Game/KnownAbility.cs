namespace EliteMud.Game;

/// <summary>
/// One skill or spell someone knows, and how well.
/// </summary>
/// <param name="Proficiency">How well, 0 to 100</param>
/// <param name="ImprovedAt">When it last improved (UTC); null if it never did</param>
public readonly record struct KnownAbility(AbilityId Ability, byte Proficiency, DateTime? ImprovedAt = null);
