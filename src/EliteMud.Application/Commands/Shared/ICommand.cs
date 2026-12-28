namespace EliteMud.Application.Commands.Shared;

/// <summary>
/// A command a character can give, player or mob. One file holds all of it: the names ([Command] on the class), the checks, what it
/// does and what everyone sees. Adding a command is adding that file; the server finds it by itself. One without
/// [Command] is not found: it is given its name where it is made, such as <see cref="AttackSkillCommand"/>.
/// </summary>
public interface ICommand
{
    /// <summary>
    /// Runs while the game state is held, so it must not wait for anything (output only queues) and can't do
    /// database work.
    /// </summary>
    void Run(CommandContext context);
}
