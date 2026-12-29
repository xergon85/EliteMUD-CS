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
public class ActMessageService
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
    /// - $o - object name
    /// - $p - object short description
    /// - $a - a/an for object
    /// - $P - short description of the victim's object
    /// </summary>
    /// <param name="message">Message template with substitution codes</param>
    /// <param name="eyes">The eyes of whoever reads it, which name the actor and the victim</param>
    /// <param name="actor">The character performing the action (optional)</param>
    /// <param name="victim">The target character (optional)</param>
    /// <param name="obj">The object involved (optional)</param>
    /// <param name="textArg">Additional text argument (optional)</param>
    /// <param name="victimObj">An object of the victim's (optional)</param>
    /// <param name="keepFirstLetter">The line begins as it is written, also when that is with a small letter</param>
    /// <returns>Formatted message ready to send</returns>
    public string FormatMessage(
        string message,
        Eyes eyes,
        object? actor = null,
        object? victim = null,
        ObjectDefinition? obj = null,
        string? textArg = null,
        ObjectDefinition? victimObj = null,
        bool keepFirstLetter = false)
    {
        if (string.IsNullOrWhiteSpace(message))
            return string.Empty;

        var result = message;

        // Determine if the reader is the actor or victim
        bool viewerIsActor = actor == eyes.Reader;
        bool viewerIsVictim = victim == eyes.Reader;

        // Actor substitutions
        if (actor != null)
        {
            if (actor is ICombatant acting)
            {
                result = result.Replace("$n", eyes.Name(acting));
            }

            result = result.Replace("$e", GetSubjectPronoun(actor, viewerIsActor));
            result = result.Replace("$m", GetObjectPronoun(actor, viewerIsActor));
            result = result.Replace("$s", GetPossessivePronoun(actor, viewerIsActor));
        }

        // Victim substitutions
        if (victim != null)
        {
            if (victim is ICombatant suffering)
            {
                result = result.Replace("$N", eyes.Name(suffering));
            }

            result = result.Replace("$E", GetSubjectPronoun(victim, viewerIsVictim));
            result = result.Replace("$M", GetObjectPronoun(victim, viewerIsVictim));
            result = result.Replace("$S", GetPossessivePronoun(victim, viewerIsVictim));
        }

        // Object substitutions
        if (obj != null)
        {
            result = result.Replace("$o", obj.Name ?? string.Empty);
            result = result.Replace("$p", obj.ShortDescription ?? string.Empty);
            result = result.Replace("$a", GetArticle(obj.Name ?? string.Empty));
        }

        if (victimObj != null)
        {
            result = result.Replace("$P", victimObj.ShortDescription ?? string.Empty);
        }

        // Text argument substitution
        if (textArg != null)
        {
            // In one pass, so a "$T" in the text itself stays as it is
            result = Regex.Replace(result, @"\$[tT]", _ => textArg);
        }

        // Capitalize first letter, after any color codes, and add line ending
        if (!string.IsNullOrEmpty(result))
        {
            if (!keepFirstLetter)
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

    /// <summary>
    /// Get indefinite article (a/an) for a word.
    /// Legacy: SANA macro
    /// </summary>
    private string GetArticle(string word)
    {
        if (string.IsNullOrEmpty(word))
            return "a";

        var firstChar = char.ToLower(word[0]);
        return "aeiou".Contains(firstChar) ? "an" : "a";
    }
}
