namespace EliteMud.Application.Commands.Shared;

/// <summary>
/// A command a character can type. One file holds all of it: the names ([Command] on the class), the checks, what it
/// does and what everyone sees. Adding a command is adding that file; the server finds it by itself.
/// </summary>
public interface ICommand
{
    /// <summary>
    /// Runs while the game state is held, so it must not wait for anything (output only queues) and can't do
    /// database work.
    /// </summary>
    void Run(CommandContext context);
}
