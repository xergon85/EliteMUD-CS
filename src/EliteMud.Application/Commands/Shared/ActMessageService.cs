using System.Text.RegularExpressions;
using EliteMud.Application.Characters;
using EliteMud.Game;

namespace EliteMud.Application.Commands.Shared;

/// <summary>
/// Message targeting flags for room broadcasting.
/// Based on legacy TO_CHAR, TO_VICT, TO_ROOM, TO_NOTVICT flags.
/// </summary>
[Flags]
public enum ActTarget
{
    /// <summary>
    /// Send message to the actor (the person performing the action)
    /// </summary>
    ToChar = 1 << 0,
    
    /// <summary>
    /// Send message to the victim/target of the action
    /// </summary>
    ToVict = 1 << 1,
    
    /// <summary>
    /// Send message to everyone in the room (including actor and victim)
    /// </summary>
    ToRoom = 1 << 2,
    
    /// <summary>
    /// Send message to everyone in the room EXCEPT actor and victim
    /// </summary>
    ToNotVict = 1 << 3
}

/// <summary>
/// Service for formatting messages with substitution codes.
/// The actual sending is done by command handlers using ConnectionContext.
/// 
/// Based on legacy comm.c perform_act() function for message formatting.
/// </summary>
public partial class ActMessageService
{
    /// <summary>
    /// Format a message with substitution codes for a specific reader.
    /// Any character can be the actor or the victim.
    ///
    /// Substitution codes:
    /// - $n - what the reader calls the actor
    /// - $N - what the reader calls the victim
    /// - $e - he/she/it (actor)
    /// - $E - he/she/it (victim)
    /// - $m - him/her/it (actor)
    /// - $M - him/her/it (victim)
    /// - $s - his/her/its (actor)
    /// - $S - his/her/its (victim)
    /// - $o - object name, or "something" if the reader can't see it
    /// - $p - what the reader calls the object
    /// - $a - a/an for object
    /// - $P - what the reader calls the other object
    /// - $t - the text, as it is
    /// </summary>
    /// <param name="message">Message template with substitution codes</param>
    /// <param name="eyes">The eyes of whoever reads it, which name the actor, the victim and the objects</param>
    /// <param name="actor">The character performing the action (optional)</param>
    /// <param name="victim">The target character (optional)</param>
    /// <param name="obj">The object involved (optional)</param>
    /// <param name="textArg">Additional text argument (optional)</param>
    /// <param name="otherObj">The other object in the sentence, such as a bag or the victim's weapon (optional)</param>
    /// <returns>Formatted message ready to send</returns>
    public string FormatMessage(
        string message,
        Eyes eyes,
        object? actor = null,
        object? victim = null,
        ObjectDefinition? obj = null,
        string? textArg = null,
        ObjectDefinition? otherObj = null)
    {
        if (string.IsNullOrWhiteSpace(message))
            return string.Empty;

        // Determine if the reader is the actor or victim
        bool viewerIsActor = actor == eyes.Reader;
        bool viewerIsVictim = victim == eyes.Reader;

        // In one pass, so a "$n" or a "$T" in what is filled in stays as it is. So does a code with nothing to fill in
        var result = Code().Replace(message, code => code.Value[1] switch
        {
            'n' when actor is ICombatant acting => eyes.Name(acting),
            'e' when actor != null => GetSubjectPronoun(actor, viewerIsActor),
            'm' when actor != null => GetObjectPronoun(actor, viewerIsActor),
            's' when actor != null => GetPossessivePronoun(actor, viewerIsActor),
            'N' when victim is ICombatant suffering => eyes.Name(suffering),
            'E' when victim != null => GetSubjectPronoun(victim, viewerIsVictim),
            'M' when victim != null => GetObjectPronoun(victim, viewerIsVictim),
            'S' when victim != null => GetPossessivePronoun(victim, viewerIsVictim),
            'o' when obj != null => eyes.See(obj) ? obj.Name : eyes.Name(obj),
            'p' when obj != null => eyes.Name(obj),
            'a' when obj != null => Article.Before(obj.Name),
            'P' when otherObj != null => eyes.Name(otherObj),
            't' or 'T' when textArg != null => textArg,
            _ => code.Value
        });

        // Capitalize first letter, after any color codes, and add line ending
        if (!string.IsNullOrEmpty(result))
        {
            result = TextCleaner.Capitalize(result);
            if (!result.EndsWith("\r\n"))
                result += "\r\n";
        }

        return result;
    }

    /// <summary>The entity's sex; Neutral for what isn't a combatant.</summary>
    private static Sex SexOf(object entity) => entity is ICombatant who ? who.Sex : Sex.Neutral;

    /// <summary>
    /// Get subject pronoun (he/she/it) based on character sex.
    /// Legacy: HSSH macro
    /// </summary>
    private static string GetSubjectPronoun(object entity, bool toSelf) => toSelf ? "you" : SexOf(entity).Subject;

    /// <summary>
    /// Get object pronoun (him/her/it) based on character sex.
    /// Legacy: HMHR macro
    /// </summary>
    private static string GetObjectPronoun(object entity, bool toSelf) => toSelf ? "you" : SexOf(entity).Object;

    /// <summary>
    /// Get possessive pronoun (his/her/its) based on character sex.
    /// Legacy: HSHR macro
    /// </summary>
    private static string GetPossessivePronoun(object entity, bool toSelf) => toSelf ? "your" : SexOf(entity).Possessive;

    [GeneratedRegex(@"\$[nNeEmMsSopPatT]")]
    private static partial Regex Code();
}
