using EliteMud.Application.Characters;
using EliteMud.Application.Commands.Shared;
using EliteMud.Application.Skills;
using EliteMud.Game;

namespace EliteMud.Application.Commands;

/// <summary>
/// Gives things in the actor's hands, or gold coins, to someone in the room: "give sword runa", "give 100 coins runa". Who it
/// is for is asked before what it is and how much. Legacy: do_give(), act.obj1.c:1047
/// </summary>
[Command("give")]
public sealed class GiveCommand(TargetFinder targets, Things things, CarryLimits limits) : ICommand
{
    public void Run(CommandContext context)
    {
        var words = ArgumentReader.Words(context.Argument);
        var amount = words.Count > 0 ? ArgumentReader.Number(words[0]) : null;
        var afterAmount = amount is null ? words : words.Skip(1).ToList();
        if (afterAmount.Count == 0)
        {
            context.Reply("Give what to who?");
            return;
        }

        if (afterAmount.Count == 1)
        {
            context.Reply("To who?");
            return;
        }

        if (Receiver(context, afterAmount[1]) is not { } receiver)
        {
            return;
        }

        if (amount is not { } coins)
        {
            GiveThings(context, receiver, afterAmount[0]);
        }
        else if (ArgumentReader.MeansCoins(afterAmount[0]))
        {
            GiveCoins(context, receiver, coins);
        }
        else
        {
            context.Reply("You can't give a number of things yet.");
        }
    }

    /// <summary>Who it is for, or null when the actor has been told why not. Legacy: give_find_vict(), act.obj1.c:997</summary>
    private ICombatant? Receiver(CommandContext context, string name)
    {
        switch (targets.Find(context.Actor, name, Scope.Characters))
        {
            case Target.Character(var found) when found != context.Actor:
                return found;

            case Target.Character:
                context.Reply("What's the point of that?");
                return null;

            case Target.NotFound(var why):
                context.Reply(why);
                return null;

            default:
                return null;
        }
    }

    /// <summary>Every thing the name means in the giver's hands, each asked about by itself, after the one before it.</summary>
    private void GiveThings(CommandContext context, ICombatant receiver, string typed)
    {
        if (ThingName.IsAllOfNothing(typed))
        {
            context.Reply("All of what?");
            return;
        }

        var name = ThingName.Parse(typed);
        var found = name?.In(things.Meant(context.Actor, name).Carried) ?? [];
        if (found.Count == 0)
        {
            context.Act.Reply(context.Actor, name switch
            {
                { Everything: true } => new Answer("You don't seem to be holding anything."),
                { Several: true } => new Answer("You don't seem to have any $t.", Typed: $"{name.Keyword}s"),
                _ => new Answer($"You don't seem to have {Article.Before(typed)} $t.", Typed: typed)
            });
            return;
        }

        foreach (var thing in found)
        {
            GiveOne(context, receiver, thing);
        }
    }

    /// <summary>Legacy: perform_object_handling(), act.obj1.c:222, with its texts at :385</summary>
    private void GiveOne(CommandContext context, ICombatant receiver, ObjectInstance thing)
    {
        if (WhyNotGive(receiver, thing) is { } why)
        {
            context.Show([new SkillMessage(SkillMessageTarget.Actor, why, receiver, Object: thing.Definition)]);
            return;
        }

        if (!context.Actor.RemoveFromInventory(thing))
        {
            return; // it isn't theirs to give
        }

        receiver.AddToInventory(thing);
        context.Show(
        [
            new SkillMessage(SkillMessageTarget.Actor, "You give $p to $N.", receiver, Object: thing.Definition),
            new SkillMessage(SkillMessageTarget.Victim, "$n gives $p to you.", receiver, Object: thing.Definition),
            new SkillMessage(
                SkillMessageTarget.Others, "$n gives $p to $N.", receiver, Object: thing.Definition, OnlySeen: true)
        ]);
    }

    /// <summary>Why the thing stays where it is, about $p and $N; null if it doesn't. Legacy: act.obj1.c:222</summary>
    private string? WhyNotGive(ICombatant receiver, ObjectInstance thing)
    {
        if (thing.Definition.IsCursed)
        {
            return "You can't let go of $p!!  Yeech!";
        }

        if (limits.HandsAreFull(receiver))
        {
            return "$N seems to have $S hands full.";
        }

        return limits.IsTooHeavy(receiver, thing) ? "$E can't carry that much weight." : null;
    }

    /// <summary>
    /// The receiver takes what there is room for, and the giver keeps the rest. Legacy: perform_give_gold(),
    /// act.obj1.c:1021, where the number overflows
    /// </summary>
    private static void GiveCoins(CommandContext context, ICombatant receiver, long amount)
    {
        var giver = context.Actor;
        if (amount == 0)
        {
            context.Reply("Heh heh heh ... we are jolly funny today, eh?");
            return;
        }

        if (!giver.Purse.TryTake(amount))
        {
            context.Reply("You haven't got that many coins!");
            return;
        }

        var coins = (int)amount; // it fits, since the purse had them
        var given = receiver.Purse.Add(coins);
        giver.Purse.Add(coins - given);

        if (given > 0)
        {
            context.Reply("Ok.");
            context.Act.ToVict(giver, "$n gives you $t.", receiver, textArg: Coins.Counted(given));
            context.Act.Send(giver, new SkillMessage(
                SkillMessageTarget.Others, "$n gives some gold to $N.", receiver, OnlySeen: true));
        }

        if (given < coins)
        {
            context.Act.ToChar(giver, "$N can't carry any more gold.", receiver);
        }
    }
}
