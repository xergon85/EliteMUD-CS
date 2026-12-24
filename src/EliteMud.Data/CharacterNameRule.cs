using System.Linq.Expressions;
using EliteMud.Data.Entities;

namespace EliteMud.Data;

/// <summary>
/// Who may give a new character a name. A living character keeps its name from everyone. A deleted one keeps it from
/// other accounts for <see cref="HeldAfterDeletion"/>, so nobody passes as a character that was just deleted, while its
/// own account can use the name again at once. Names are compared ignoring case, by the column's NOCASE comparison.
/// </summary>
public static class CharacterNameRule
{
    public static readonly TimeSpan HeldAfterDeletion = TimeSpan.FromDays(90);

    /// <summary>The characters that keep <paramref name="name"/> from that account; the name is free if there are none.</summary>
    public static Expression<Func<Character, bool>> KeepsNameFrom(int accountId, string name, DateTime utcNow)
    {
        var released = utcNow - HeldAfterDeletion;
        return character => character.Name == name
            && (character.DeletedAt == null
                || (character.AccountId != accountId && character.DeletedAt > released));
    }
}
