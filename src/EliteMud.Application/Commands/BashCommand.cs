using EliteMud.Application.Combat;
using EliteMud.Application.Commands.Shared;
using EliteMud.Application.Skills;
using EliteMud.Application.World;
using EliteMud.Game;

namespace EliteMud.Application.Commands;

/// <summary>
/// Run into someone, or a door, with your shield (legacy do_bash, act.offensive.c:484-583). Whoever you're fighting
/// comes first, then a character by that name, then a door. Attacking is <see cref="BashSkillExecutor"/>; breaking the door
/// down is here.
/// </summary>
[Command("bash")]
public sealed class BashCommand(
    IWorldState worldState, TargetFinder targets, AttackRules rules, BashSkillExecutor bash, EffectiveStats stats,
    Random? random = null)
    : ICommand
{
    private const int TooWeakForDoors = 25;

    private readonly Random _random = random ?? Random.Shared;

    public void Run(CommandContext context)
    {
        var actor = context.Actor;

        // Mobs have no skills yet (#72)
        if (actor is MobInstance)
        {
            context.Reply("You don't know how to bash!");
            return;
        }

        // Legacy asks for the shield before it looks for anyone
        if (bash.WhyNot(actor) is { } reason)
        {
            context.Reply(reason);
            return;
        }

        var target = actor.Fighting is { } opponent
            ? new Target.Character(opponent)
            : targets.Find(actor, context.Argument, Scope.Characters, Scope.Exits);

        switch (target)
        {
            case Target.Character(var victim):
                BashCharacter(context, victim);
                break;
            case Target.Exit(var exit):
                BashDoor(context, exit);
                break;
            case Target.NotFound(var why):
                context.Reply(why);
                break;
        }
    }

    private void BashCharacter(CommandContext context, ICombatant victim)
    {
        switch (Attack.Start(context.Actor, victim, rules))
        {
            case AttackAttempt.Allowed(var attack):
                context.Show(bash.Execute(attack).Messages);
                break;
            case AttackAttempt.Refused(var why):
                context.Reply(why);
                break;
        }
    }

    /// <summary>Legacy: act.offensive.c:505-547</summary>
    private void BashDoor(CommandContext context, ExitDefinition exit)
    {
        var actor = context.Actor;
        if (actor.HitPoints <= TooWeakForDoors)
        {
            context.Reply("You feel too weak to bash the door down");
            return;
        }

        var door = worldState.GetDoorState(actor.RoomId, exit.Direction);
        if (!exit.IsDoor || door == null)
        {
            context.Reply("That's absurd.");
            return;
        }

        if (door.IsBroken)
        {
            context.Reply("Heck.. it's already broken!");
            return;
        }

        if (!door.IsClosed)
        {
            context.Reply("Heck.. it ain't even closed!");
            return;
        }

        var chance = actor.GetSkill(SkillType.Bash) + StrengthApply.BashDoor(
            stats.Get(actor, AffectLocation.Strength), stats.StrengthAdd(actor));
        if (_random.Next(1, 1001) > chance || exit.Bashproof)
        {
            // It hurts, but never kills
            context.Reply("You bounce off the door.");
            actor.HitPoints = (short)Math.Max(1, actor.HitPoints - _random.Next(1, 26));
            return;
        }

        worldState.BreakDoor(actor.RoomId, exit.Direction);
        context.Act.ToNotChar(actor, $"$n bashes down the {exit.Name ?? "door"}.");
        context.Reply("*smash*");

        // The other side breaks too, if there is one that leads back here
        var otherSide = worldState.World.Rooms.GetValueOrDefault(exit.TargetRoomId)?.Exits.FirstOrDefault(
            back => back.Direction == WorldState.GetReverseDirection(exit.Direction) && back.TargetRoomId == actor.RoomId);
        if (otherSide != null)
        {
            context.Act.BroadcastToRoom(exit.TargetRoomId, otherSide.Name is { } name
                ? $"The {name} is bashed down from the other side."
                : "A door is bashed down.");
        }
    }
}
