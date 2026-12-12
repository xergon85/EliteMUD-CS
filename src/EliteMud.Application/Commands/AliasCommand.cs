using EliteMud.Application.Commands.Shared;

namespace EliteMud.Application.Commands;

/// <summary>
/// List, set and remove your own aliases (legacy do_alias, modify.c:792): alias mm cast 'magic missile', and alias mm
/// to remove it.
/// </summary>
[Command("alias")]
public sealed class AliasCommand : ICommand
{
    public void Run(CommandContext context)
    {
        if (context.Actor.Aliases is not { } aliases)
        {
            return;
        }

        var words = context.Argument.Trim().Split(' ', 2);
        var name = words[0];
        var text = words.Length > 1 ? words[1].TrimStart() : string.Empty;

        switch (name.ToLowerInvariant())
        {
            case "" when aliases.All.Count == 0:
                context.Reply("alias [SHORT] [REPLACE]  or  alias clear");
                break;
            case "":
                foreach (var alias in aliases.All)
                {
                    // #N ends a color in the text
                    context.Reply($"  {alias.Name,8} = [{alias.Text}#N]");
                }

                break;
            case "save" or "load":
                context.Reply("Your aliases are saved with your character.");
                break;
            case "clear":
                aliases.Clear();
                context.Reply("Removing all aliases.");
                break;
            case var _ when text.Length == 0:
                context.Reply(aliases.Remove(name) ? "Alias removed." : "No such alias to remove.");
                break;
            default:
                context.Reply(aliases.Set(name, text) ?? $"Ok - {name} = {aliases.Find(name)!.Text}");
                break;
        }
    }
}
