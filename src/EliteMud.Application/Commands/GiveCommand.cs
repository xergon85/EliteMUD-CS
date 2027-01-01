using EliteMud.Application.Commands.Shared;
using EliteMud.Application.Skills;
using EliteMud.Game;

namespace EliteMud.Application.Commands;

/// <summary>
/// Gives gold coins to someone in the room: "give 100 coins runa". Things can't be given yet. Who it is for is asked before
/// what it is and how much. Legacy: do_give(), act.obj1.c:1047
/// </summary>
[Command("give")]
public sealed class GiveCommand(TargetFinder targets) : ICommand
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

        if (amount is { } coins && ArgumentReader.MeansCoins(afterAmount[0]))
        {
            GiveCoins(context, receiver, coins);
        }
        else
        {
            context.Reply("You can only give gold coins so far.");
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
