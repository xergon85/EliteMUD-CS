namespace EliteMud.Game;

/// <summary>
/// A skill that may take the place of a blow when an attack is due, without anyone typing it. Legacy: hit(),
/// "Skills that replace attacks", fight.c:1171
/// </summary>
/// <param name="Chance">How many of 100 rolls at an attack succeed</param>
public sealed record Trigger(SkillId Skill, int Chance);
