using EliteMud.Application.Characters;
using EliteMud.Application.Commands.Shared;
using EliteMud.Application.Progression;
using EliteMud.Application.Session;
using EliteMud.Game;
using System.Text;

namespace EliteMud.Application.Commands;

/// <summary>
/// Shows all players currently online whom the reader can see, wherever they are, but not the linkless: legacy lists
/// connections (act.informative.c:1440).
/// Matches legacy EliteMUD format:
/// 
/// #rPlayers
/// -------#N
/// [level class] #CName#N title
/// ...
/// X visible characters displayed.
/// </summary>
[Command("who", DuringWait = true)]
public sealed class WhoCommand(Visible visible, RulesContent rules, ICharacterOutput connections) : ICommand
{
    public void Run(CommandContext context)
    {
        var players = visible.InGame(context.Actor).Players
            .Where(player => connections.IsConnected(player))
            .ToList();
        var output = new StringBuilder();

        // Header - red "Players" with separator
        output.AppendLine("#rPlayers");
        output.AppendLine("-------#N");

        // List each player
        foreach (var player in players.OrderBy(p => p.Name, StringComparer.OrdinalIgnoreCase))
        {
            // Legacy CLASS_ABBR: the class's abbreviation from content, with its colours
            var classAbbr = rules.Classes.TryGetValue(player.CharacterClass, out var characterClass)
                ? characterClass.Abbreviation
                : player.CharacterClass;
            var title = PlayerProgression.DisplayTitle(player, rules);
            
            // Format: [level class] #CName#N title
            output.AppendLine($"[#Y{player.Level,2}#N {classAbbr}] #C{player.Name}#N {title}");
        }

        // Footer - player count
        output.AppendLine();
        output.Append($"#N{players.Count} visible characters displayed.");

        // No line ending after the count, unlike the other commands
        context.Send(output.ToString());
    }
}
