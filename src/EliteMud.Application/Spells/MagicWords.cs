using System.Text;
using EliteMud.Application.Commands.Shared;
using EliteMud.Application.World;
using EliteMud.Game;

namespace EliteMud.Application.Spells;

/// <summary>
/// A caster says the magic words of a spell aloud (legacy say_spell, spell_parser.c:241). Every other character in the
/// room hears them; those of the caster's class, and those whose spellcraft beats a roll, hear which spell it is.
/// </summary>
/// <param name="spellcraft">
/// How well a listener knows spellcraft (legacy SKILL_SPELLCRAFT). Nobody can have it yet, so it is 0.
/// </param>
public sealed class MagicWords(
    ActMessenger act, IWorldState world, Random? random = null, Func<ICombatant, int>? spellcraft = null)
{
    // Legacy's table, in its order
    private static readonly (string From, string To)[] Syllables =
    [
        (" ", " "), ("ar", "abra"), ("au", "kada"), ("bless", "fido"), ("blind", "nose"), ("bur", "mosa"),
        ("cu", "judi"), ("de", "oculo"), ("en", "unso"), ("light", "dies"), ("lo", "hi"), ("mor", "zak"),
        ("move", "sido"), ("ness", "lacri"), ("ning", "illa"), ("per", "duda"), ("ra", "gru"), ("re", "candus"),
        ("son", "sabru"), ("tect", "infra"), ("tri", "cula"), ("venus", "berg"),
        ("a", "a"), ("b", "b"), ("c", "q"), ("d", "e"), ("e", "z"), ("f", "y"), ("g", "o"), ("h", "p"), ("i", "u"),
        ("j", "y"), ("k", "t"), ("l", "r"), ("m", "w"), ("n", "i"), ("o", "a"), ("p", "s"), ("q", "d"), ("r", "f"),
        ("s", "g"), ("t", "h"), ("u", "j"), ("v", "z"), ("w", "x"), ("x", "n"), ("y", "l"), ("z", "k")
    ];

    private readonly Random _random = random ?? Random.Shared;
    private readonly Func<ICombatant, int> _spellcraft = spellcraft ?? (_ => 0);

    /// <summary>One line to each other character in the caster's room; the caster hears nothing.</summary>
    public void Say(ICombatant caster, string spell)
    {
        var words = Words(spell, _random);
        // Legacy act() reaches only those awake (SENDOK)
        var listeners = world.Population.CharactersIn(caster.RoomId)
            .Where(listener => listener != caster && listener.Position > Position.Sleeping);
        foreach (var listener in listeners)
        {
            var understood = listener.CharacterClass == caster.CharacterClass
                || _random.Next(1, 86) + caster.Level < _spellcraft(listener);
            act.ToVict(caster, "$n {utters^mumbles^recites} the {words^formula}, '$t'", listener,
                textArg: understood ? spell : words);
        }
    }

    /// <summary>
    /// The spell's name in syllables from legacy's table, with 1 character in 6, spaces too, changed to any letter.
    /// </summary>
    public static string Words(string spell, Random random)
    {
        var words = new StringBuilder();
        var at = 0;
        while (at < spell.Length)
        {
            var from = at;

            // As legacy, a match doesn't start the table over: it goes on down from there
            foreach (var syllable in Syllables)
            {
                if (spell.AsSpan(at).StartsWith(syllable.From))
                {
                    words.Append(syllable.To);
                    at += syllable.From.Length;
                }
            }

            // A character the table doesn't have is left out
            if (at == from)
            {
                at++;
            }
        }

        for (var character = 0; character < words.Length; character++)
        {
            if (random.Next(0, 6) == 0)
            {
                words[character] = (char)('a' + random.Next(0, 26));
            }
        }

        return words.ToString();
    }
}
