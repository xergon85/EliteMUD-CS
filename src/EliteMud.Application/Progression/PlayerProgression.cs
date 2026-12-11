using EliteMud.Game;
using Microsoft.Extensions.Logging;

namespace EliteMud.Application.Progression;

/// <summary>
/// Applies experience changes to a player: the XP, and on a level-up the new maximum points, stats, level and
/// title. The rules themselves are in <see cref="ExperienceService"/>.
/// </summary>
public sealed class PlayerProgression
{
    private readonly ExperienceService _experience;
    private readonly RulesContent _rules;
    private readonly ILogger<PlayerProgression> _log;

    public PlayerProgression(ExperienceService experience, RulesContent rules, ILogger<PlayerProgression> log)
    {
        _experience = experience;
        _rules = rules;
        _log = log;
    }

    /// <summary>Add (or with a negative amount, remove) experience, levelling up when it crosses the threshold.</summary>
    public ProgressionResult GainExperience(PlayerState player, int amount)
    {
        var characterClass = Lookup(_rules.Classes, player.CharacterClass, "class", player);
        var gain = _experience.GainExperience(characterClass, player.Level, player.Experience, amount);
        player.Experience = gain.Experience;
        if (!gain.LeveledUp)
        {
            return new ProgressionResult(gain.Messages, false);
        }

        var race = Lookup(_rules.Races, player.Race, "race", player);
        var levelUp = AdvanceOneLevel(player, characterClass, race);

        player.SaveRequested = true;
        _log.LogInformation("{Player} advanced to level {Level}", player.Name, player.Level);
        return new ProgressionResult(gain.Messages.Concat(levelUp.Messages).ToList(), true);
    }

    /// <summary>
    /// Set the level directly (the setlevel test command), like legacy do_advance. Going up runs the real level-up
    /// once per level, so points and stats grow as if earned. Going to the same or a lower level first rebuilds the
    /// character as a new level 1 (legacy do_start) and then levels up from there. XP resets to 0.
    /// Unlike do_start, skills and affects are kept: clearing them would only get in the way of testing.
    /// </summary>
    public SetLevelResult SetLevel(PlayerState player, int level)
    {
        var characterClass = Lookup(_rules.Classes, player.CharacterClass, "class", player);
        var race = Lookup(_rules.Races, player.Race, "race", player);
        var from = player.Level;
        var rebuilt = level <= player.Level;
        if (rebuilt)
        {
            Restart(player);
        }

        int hitPoints = 0, mana = 0, movement = 0;
        while (player.Level < level)
        {
            var levelUp = AdvanceOneLevel(player, characterClass, race);
            hitPoints += levelUp.HitPointGain;
            mana += levelUp.ManaGain;
            movement += levelUp.MovementGain;
        }

        player.Level = (byte)level;
        player.Experience = 0;
        player.Title = ExperienceService.Title(characterClass, race, (Sex)player.Sex, player.Level);
        player.SaveRequested = true;
        return new SetLevelResult(from, level, rebuilt, hitPoints, mana, movement);
    }

    /// <summary>Back to a new level 1 character: starting stats and points (legacy do_start).</summary>
    private static void Restart(PlayerState player)
    {
        player.Level = 1;
        player.Strength = player.Intelligence = player.Wisdom = CharacterStart.Stat;
        player.Dexterity = player.Constitution = player.Charisma = CharacterStart.Stat;
        player.StrengthAdd = 0;
        // Current and maximum, as character creation sets them; the level-ups after this raise the maximums only
        player.HitPoints = player.MaxHitPoints = CharacterStart.HitPoints;
        player.Mana = player.MaxMana = CharacterStart.Mana;
        player.Movement = player.MaxMovement = CharacterStart.Movement;
    }

    /// <summary>
    /// The player's title, or for a character that has none yet the class title for their level, as legacy
    /// sets one at creation.
    /// </summary>
    public static string DisplayTitle(PlayerState player, RulesContent rules)
    {
        if (!string.IsNullOrEmpty(player.Title))
        {
            return player.Title;
        }

        return rules.Classes.TryGetValue(player.CharacterClass, out var characterClass)
               && rules.Races.TryGetValue(player.Race, out var race)
            ? ExperienceService.Title(characterClass, race, (Sex)player.Sex, player.Level)
            : "";
    }

    /// <summary>One level-up applied to the player: maximums, stats, level and title.</summary>
    private LevelUpResult AdvanceOneLevel(PlayerState player, ClassDefinition characterClass, RaceDefinition race)
    {
        var levelUp = _experience.AdvanceLevel(characterClass, race, player.Level, Abilities(player));

        // Legacy raises the maximums only; current points refill over time
        player.MaxHitPoints = (short)(player.MaxHitPoints + levelUp.HitPointGain);
        player.MaxMana = (short)(player.MaxMana + levelUp.ManaGain);
        player.MaxMovement = (short)(player.MaxMovement + levelUp.MovementGain);
        Apply(player, levelUp.Abilities);
        player.Level++;

        // Legacy skips this for players with NOTITLE; that flag doesn't exist yet
        player.Title = ExperienceService.Title(characterClass, race, (Sex)player.Sex, player.Level);
        return levelUp;
    }

    /// <summary>XP the player needs for the next level.</summary>
    public int ExpNeeded(PlayerState player) =>
        _experience.ExpNeeded(Lookup(_rules.Classes, player.CharacterClass, "class", player), player.Level);

    // Characters with an unknown class or race are refused at login, so this means content changed under a player
    private static T Lookup<T>(IReadOnlyDictionary<string, T> definitions, string id, string kind, PlayerState player) =>
        definitions.TryGetValue(id, out var definition)
            ? definition
            : throw new InvalidOperationException($"{player.Name} has unknown {kind} '{id}'");

    private static AbilityScores Abilities(PlayerState player) => new(
        player.Strength,
        player.StrengthAdd,
        player.Intelligence,
        player.Wisdom,
        player.Dexterity,
        player.Constitution,
        player.Charisma);

    private static void Apply(PlayerState player, AbilityScores abilities)
    {
        player.Strength = (sbyte)abilities.Strength;
        player.StrengthAdd = (sbyte)abilities.StrengthAdd;
        player.Intelligence = (sbyte)abilities.Intelligence;
        player.Wisdom = (sbyte)abilities.Wisdom;
        player.Dexterity = (sbyte)abilities.Dexterity;
        player.Constitution = (sbyte)abilities.Constitution;
        player.Charisma = (sbyte)abilities.Charisma;
    }
}
