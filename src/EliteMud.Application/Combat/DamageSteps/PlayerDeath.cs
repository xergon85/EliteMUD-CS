using EliteMud.Application.Progression;
using EliteMud.Application.Skills;
using EliteMud.Application.World;
using EliteMud.Game;

namespace EliteMud.Application.Combat.DamageSteps;

/// <summary>
/// Legacy die() and raw_kill() for a player: a corpse with their things where they fell, the death penalty, their
/// affects gone without a word, and out of the game (legacy extract_char). They come back in the temple with 1 hit
/// point, and the mana and movement they died with.
/// </summary>
public sealed class PlayerDeath : IDamageStep
{
    private readonly CombatExperience _combatExperience;
    private readonly IWorldState _worldState;
    private readonly IWayOut _wayOut;

    public PlayerDeath(CombatExperience combatExperience, IWorldState worldState, IWayOut wayOut)
    {
        _combatExperience = combatExperience;
        _worldState = worldState;
        _wayOut = wayOut;
    }

    public void Apply(DamageContext context)
    {
        if (!context.VictimDied || context.Victim is not PlayerState victim)
        {
            return;
        }

        _worldState.CreatePlayerCorpse(victim, victim.RoomId);
        var penalty = _combatExperience.Died(victim);

        // Now and not when they come back: if saving fails, they come back as they are here
        victim.HitPoints = 1;
        victim.Position = Position.Standing;
        victim.RemoveAllAffects();
        _worldState.Population.Move(victim, CharacterStart.StartRoom);
        _wayOut.LeaveDead(victim);

        foreach (var line in penalty.Messages)
        {
            context.Messages.Add(new SkillMessage(SkillMessageTarget.Victim, line, victim));
        }
    }
}
