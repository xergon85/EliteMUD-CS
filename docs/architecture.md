# How we design EliteMUD

Start with something a player or builder wants to do. Then ask **what should the next
example cost?** A builder who knows how to write Cure Light should be able to make
Meadow Mend by editing a copy. The name and numbers belong in content. The heal effect
owns how much HP the target actually gains. Casting owns the cost.

Use the [intents](intents/) for the decisions behind a feature and the [vision notes](vision/)
for ideas still under discussion. Check today's code before relying on an old description.
For gameplay, start with the original C behaviour. Cite the file and line in the intent
and record deliberate differences with the owner's decision.

## How the game fits together

Follow a change from the left to see which rules and state it touches. Follow the
arrows backwards to find other callers to test. This diagram shows how the game
runs. The [roadmap](roadmap.md) covers what's playable and what's missing.

```mermaid
flowchart LR
    player[Telnet player] --> session[Login and session]
    session -->|typed lines| commands[Input queue and commands]
    commands --> actions[Character actions]
    clock[Game clock] --> ai[Mob decisions]
    ai -->|movement| world[Rooms and items]
    ai -->|start a fight| combat[Combat]
    actions --> world
    actions --> combat
    actions --> magic[Spell casting]
    clock -->|next round| combat
    clock -->|game hour| tick[Affects, regeneration and bleeding]
    combat --> characters[Players and mobs]
    magic --> characters
    tick --> characters
    session -->|join or leave| characters
```

A mob can perform an action without a Telnet session. Mob AI still moves mobs
directly, and starts a fight the way a player does ([below](#every-fight-starts-with-an-attack)). When changing a rule
like who may enter a room, check both player movement and AI movement.

**One change at a time.** Commands, tick passes, joins, leaves and reads for saving
share `GameStateGate`. Take the snapshot under the gate and do database work outside
it. Sessions can queue output while the gate is held.

**One lock per character for entering and deleting.** `CharacterLocks` covers entering,
from checking whether the character is online to being in the world, and deleting. It may
be held during database work. Take it before `GameStateGate`, never while holding the gate.

**Two kinds of data.** Versioned files define the world and its rules. SQLite keeps
accounts and character progress. For a saved spell, the character remembers what
they know and the loaded content determines what the spell does today.

## Who owns training

The class owns the learning level, proficiency cap and practice factor for
each ability it teaches. Shared progression rules combine the character's
classes. A class can contribute to the price, cap and practice gain before
the character qualifies through it. A class that never teaches the ability
contributes nothing. At least one class must qualify for training.

The character owns earned proficiency. Changing class access preserves that
knowledge. A known spell uses the ordinary casting checks independently of
the learning level. Casting, item activation and restoration need no guild
or class lookup for learning eligibility. Adding a teacher changes its class
entry alone. Derive reverse lookups from the same data.

The class files hold these rows as `training` ([a class says what it
teaches](intents/67-class-says-what-it-teaches.md)), and `ClassTraining` checks them against
the skill and spell files. No training rule uses them yet; the [plan](plans/class-training.md)
has the next steps. See the [schema](content-schema.md) for the current file formats.

## Put each decision where every caller needs it

Take [`bash guard`](intents/04-bash-is-one-command.md). What happens if a mob can
perform the same action without typing a command?

| Question | Who answers it |
| --- | --- |
| Did the connection receive a complete line, and when can it run? | The Telnet session and input queue in Server. |
| Does `guard` mean a character or a door? | `BashCommand` chooses the search order. [`TargetFinder`](intents/05-finding-a-target.md) handles matching. |
| Who is there that this character can see? | [`Visible`](#three-helpers-ask-who-sees-what), in the room or in the whole game. |
| Which things are around this character, and which does `2.bag` mean? | [`Things` and `ThingName`](#one-place-finds-things). The command names the places, in its order. |
| Can this character see the thing? | [`Things.SeenBy`](#one-place-finds-things), which leaves out what they can't see. |
| What is a thing called in a sentence? | [`ActMessenger`](#a-sentence-and-its-things), from an `Answer` or a line with `$p` and `$P`. |
| Is this thing money, how much, and how does a pile of it look? | [`Coins`](intents/74-mobs-carry-gold.md). A command that takes such a thing puts the coins in the purse, and doesn't leave the thing with them. |
| How many coins does someone have, and how many more is there room for? | [`who.Purse`](intents/76-everyone-has-a-purse.md), a player's and a mob's alike. Only its `Add`, `TryTake` and `Empty` change it, so a command says where the coins come from and where they go: `TryTake` here and `Add` there, or `WorldState.LeaveCoins` for the floor. What `Add` had no room for stays with whoever had it. |
| Is there room for one more thing with this character? | [`CarryLimits`](intents/77-how-much-you-can-carry.md), for a player and a mob alike: `HandsAreFull` and `IsTooHeavy`. It gives no reason back, since each command has its own words for it. Nothing that gives someone back what was theirs asks it, such as loading a save. |
| What does a thing weigh, and can it be picked up? | `thing.Weight`, which has what is in it too, and `thing.Definition.CanBeTaken`. Nobody else adds up weights or reads "Take". |
| Can someone let go of the thing? | [`thing.Definition.IsCursed`](intents/78-give-things-and-curses.md), the only one that reads "NoDrop" on a thing. `give` and `drop` ask it, each with its own words. It is about the thing itself, and not what is in it. |
| How does a thing go from one character to another? | `RemoveFromInventory` and then `AddToInventory`, which every `ICombatant` has. They ask nothing, so the command asks the curse and `CarryLimits` first, for each thing after the one before it has moved. |
| What does a reader call someone, and do they read the line at all? | [`ActMessenger`](#three-helpers-ask-who-sees-what), with the reader's `Eyes`. |
| Does the attacker have the required shield? | Bash's file says so (`requires`), and `ContentSkill` checks it for every caller. |
| May these characters attack each other here? | `Attack.Start` runs the shared rules in `AttackRules`. |

Keep one file per command in Application, with its names, checks, behaviour and
messages together. See the [command migration](plans/command-architecture.md)
for how existing handlers move across. Share the action through
`ICombatant` today so players and mobs follow the same rules. Keep a choice specific to one
command there until another use needs it. Bash's target priority is one such choice.

**Make impossible combinations unrepresentable where practical.** Damage to another character takes
an `Attack`. A stat modifier requires a modifiable stat. Use types for those guarantees.
When permission depends on the current room or characters, check it at the time of the
action. A caller should get the reason for refusal without repeating the rule.

## Prove what the next example costs

| Change | What the author supplies | What stays unchanged |
| --- | --- | --- |
| Another spell using an existing effect | A file under `content/rules/spells/` with a fresh positive ID and slug | C# spell classes, registration and casting |
| Another effect kind, helpful or hostile | Its fields, whether it takes an attack, typed behaviour and handler, registered together | `CastCommand`, `ISpellHandler`, `EffectSpell` and `SpellCasting` |
| Another saving throw a spell can name | A stat that is an `ISavingThrow`, with any key but `none` | The damage effect, its `save` field and the spell code |
| Another [affect](intents/70-claw-blinds.md) that skills can give | A file under `content/rules/affects/` with a fresh positive ID and slug | `afflict`, the loaders, the save and the tick |
| Another stat | A stat definition with its inputs and tests | The resolver, generated registration logic and legacy location codes |
| Another [damage type](intents/51-damage-type.md) | One entry in `DamageType`: its name, its words, [what is read when it kills and when it misses](intents/63-deaths-and-misses-read-as-legacy.md), and what it can do. Without its texts it doesn't compile | The fight's messages, the loaders, the validation and the tests |
| Another text with "he", "him" or "his" | `who.Sex.Subject`, `Object` or `Possessive`, or `$e`, `$m` and `$s` in an `act()` text ([sex](intents/64-sex-is-a-type.md)) | `Sex`, which has the words, and no question of who is a mob |
| Another [mob](intents/52-mob-by-level.md) | Its name, its level and what is special about it | `MobByLevel`, which gives every mob the rest, and both loaders |
| Another [skill used as an attack](intents/60-kick-and-bash-from-files.md) | A file under `content/rules/skills/` with a fresh positive ID: what it requires, its [checks](intents/65-backstab-from-a-file.md), its effects, among them [another skill](intents/68-circle-uses-backstab.md), its texts, a `command` if it can be typed, and a `trigger` if it happens by itself | C# skill classes, commands, `TriggerOrBlow`, `CombatRound` and the loaders |
| Another kind of [check](intents/65-backstab-from-a-file.md) for whether a skill hits | A class that is an `ISkillCheck`, its record in `WrittenCheck`, how the file writes it in `ContentLoader.ReadCheck`, and its line in `SkillChecks` | `ContentSkill`, `ContentSkillAttack`, the commands and the other checks |
| Another [skill used as an attack](intents/56-triggers.md) that effects can't express | A class that is an `IAttackSkill`: its number, what it costs in waiting, why someone can't use it, and what it does; and its line among the services, `AddSingleton<IAttackSkill, ItsClass>()` in `CommandServiceCollectionExtensions` | `TriggerOrBlow`, `CombatRound` and the loaders; a player's command can use the same class |
| Another [mob class](intents/54-mob-skills.md), or a change to one | A file under `content/mob-classes/` with its skills | The mobs, both loaders, the store and the fight |
| Another rule for every attack | An `IAttackRule` and its place in the ordered list | Individual skills, spells and mob callers |
| Another reason not to see [someone](intents/71-who-a-blind-character-can-see.md) or [something](intents/75-something-in-your-hands.md) | An `ISightRule`, which answers for characters and for things, and its place in `Sight.Standard` | `Eyes`, `ActMessenger`, `Visible` and `Things`, and so names in messages, every line that is only seen, `TargetFinder`, `who`, `tell`, `consider`, `track`, mobs and every command that takes a thing |
| Another command that [takes a thing](intents/72-one-place-finds-things.md) | The places it looks in, in order, through `SeenBy`, whether it takes several, and its own refusals, each an [`Answer`](intents/73-things-keep-their-own-article.md) | `Things`, `ThingName`, `ActMessenger` and the other commands |
| Another content type in its own folder | Its folder and a reader for its documents | `ContentDiscovery` and the other readers |

Try the change through the same interface a real author would use. [Meadow Mend](intents/20-meadow-mend.md)
starts with a disposable copy of the spell files. A test-only stat should work without a
legacy number. Keep those examples in tests. Introduce a new way to vary behaviour when
you can show what varies and which callers it simplifies.

Use [architecture tests](../tests/EliteMud.Tests/Architecture/) to guard dependencies
that must stay out. Include shared interfaces in the check. Adding a healing-specific
method to `ISpellHandler` would teach every spell about healing even if casting never
mentioned the concrete handler.

### A hostile effect takes an attack

An effect kind says what using it takes. `FriendlyUse` holds the actor and the target.
`HostileUse` holds an `Attack`, which only `Attack.Start` gives out, and both
participants come from it, so there is no other victim to pass. A bound effect is an
`IBoundEffect<FriendlyUse>` or an `IBoundEffect<HostileUse>`, and a spell of a hostile one
must be for `SingleEnemy`. Casting asks which it is once, for every kind
([damage in content](intents/28-content-driven-damage.md)).

| Question | Who answers it |
| --- | --- |
| May these characters fight here? | `Attack.Start`, before anything is spent. |
| What does a cast cost, and what is worked out before it is paid? | `SpellCasting`. |
| What do magic resistance and a save do to damage that names them? | `DamageHandler`. |
| What does a hit do, fight, death and experience included? | `CombatDamage`, which knows no spell and no save. |
| What is it called, how is it told, and what gave it? | `EffectOwner` supplies the name and a skill's texts, and `IEffectUse` the origin. |

Effects know nothing of spells, so skills use the same ones, and an item can. `EffectAuthorizationTests`
guards that through every signature an effect has, finds any third use in the game's
assemblies, and shows that the ways around an attack don't compile. An `Attack` is for now: prepare and apply in the same action, and
never keep one for a later tick.

### An affect that several things give has a file

What an affect is and who gives it are apart ([claw blinds](intents/70-claw-blinds.md)). `rules/affects/blindness.json` says
what blindness changes, and claw's `afflict` says for how long, what resists it and what is read. The affect's source is its
own number, `affect 1`, so whoever gives it, nobody has it twice, a save restores it without knowing who gave it, and a cure
has one thing to take away. An affect that only one spell gives, such as bless, stays in the spell's file.

`AffectCatalog` binds the files before the effects are bound, so that `afflict` can look up the one it names. `Blindness.Is`
answers whether someone is blind, for any body, and nobody else reads the flag.

### Three helpers ask who sees what

```mermaid
flowchart LR
    commands[Commands, skills and the server] -->|a line| act[ActMessenger]
    fights[Fights and effects] -->|a SkillMessage| act
    finders[TargetFinder, consider, track, who, tell, rescue] -->|who is there?| visible[Visible]
    mobs[Mob AI] -->|who is there?| visible
    takers[Commands that take a thing, disarm, mob AI] -->|which things?| things[Things]
    act --> sight[Sight]
    visible --> sight
    things --> sight
    sight --> eyes[One reader's Eyes]
    act -->|the eyes| format[ActMessageService]
```

Nobody else asks, so nobody else has to remember to. `ActMessenger` sends every line about someone, and `Visible` gives whoever
looks for someone only those they can see: `visible.InRoom(actor).Mobs`, `visible.InGame(actor).Players`. It says only who is
there. How a name is matched, in which order, who is preferred and what is answered belong to the one who asks. `Things` does the
same for [things](#one-place-finds-things).

`Attack`, with `AttackStarter` and `CombatRound` that start one, still takes a `Sight`, to remember what the victim saw.
`SightRuleTests` has the list: a new class that takes a `Sight` fails it, and should use one of the three helpers.

`Sight` keeps the list of `ISightRule`s, as `AttackRules` keeps its own, and `Sight.Of(reader)` gives one reader's `Eyes`,
a player's or a mob's ([who a blind character can see](intents/71-who-a-blind-character-can-see.md)). They answer two
questions: `See(other)`, yes or no and never why, and `Name(other)`, "you", the name or "someone". Being blind is the only
reason yet, and everyone sees themselves. They answer the same two about a thing: `See(sword)`, and `Name(sword)`, its name or
"something". Only `Eyes` has the words "someone" and "something".

`ActMessageService` fills in a text. It is given the reader's eyes, and asks them only for names.

A line about someone goes through `ActMessenger` with `$n` and `$N`, never with a name put into the text, so that whoever can't
see them reads "someone". What a player typed goes in as `$t`, so that nothing in it is filled in.

A line is only seen, or it is told, and it says which where it is written: `act.RoomSees(thor, "$n rests.")` or
`act.RoomIsTold(thor, "$n sits down.")` in the code of a command, `OnlySeen` on a `SkillMessage`, and `onlySeen` in a skill's
file. One that is only seen is about the first it names, `$n` or `$N`. Whoever it is about, and the victim of a skill, always
read their own lines. `AreTold` is for players elsewhere too, as with `gossip` and `shout`.

The messages of an attack are sent after all of it has happened, and by then a claw can have blinded the victim or a death
have taken their blindness. So `Attack.Start` keeps whether the victim saw the attacker, and `ActMessenger` puts that into
the eyes it hands over for the victim's lines (`Eyes.AsWhen`).

### One place finds things

What a player names is found in two parts ([one place finds things](intents/72-one-place-finds-things.md)). `Things` knows where
things are: `things.SeenBy(thor)` has what he carries, what he wears and what is on the floor, and knows no names. `ThingName`
knows what was typed, `sword`, `2.sword`, `all.sword` or `all`, and looks through any lists it is given, also a bag's contents.

```csharp
var seen = things.SeenBy(thor);
var bag = ThingName.Parse("2.bag")?.OneIn(seen.Carried, seen.OnTheFloor);
```

`SeenBy` leaves out what they can't see, so a command never asks whether anyone is blind
([something in your hands](intents/75-something-in-your-hands.md)). `things.Around(thor)` has the same places with all there is.
It is for the few that work without seeing, as in legacy: `wield`, `hold`, having a key, and "all" in `drop`, `give`, `wear` and
`remove`, which share that choice in `Things.Meant`.

The first place that has a match answers, and each counts from 1. A thing is found by a whole keyword (`NameRule`), and never by
the text players see. The command chooses the places and says what is refused. Characters are found by `TargetFinder`.

`2.sword` is the second sword in the list players see, since both go by the order the things lie in. `ThingOrder` decides it when
a thing is put somewhere, as in legacy: in hands and on the floor a new kind goes first and the same things stay together, and
in a bag or a corpse the newest is first. Whoever lists things shows them as they lie, and never turns them around.

`ThingRuleTests` has the lists of who may read a thing's keywords, what someone carries or wears, and the floor: a new command
that looks for a name by itself fails it. So does one that uses `Around` and isn't on its list, which has the reason for each.

### A sentence and its things

A command says which sentence, and which things it is about, and only `ActMessageService` puts their names in
([things keep their own article](intents/73-things-keep-their-own-article.md)). `$p` is the thing and `$P` the other one, such
as the bag it is in or the victim's weapon. A thing's text brings its own "a" or "the", so a sentence never has one before it.
Whoever can't see the thing reads "something". A row in a list has no sentence, and asks `things.NameFor`.

```csharp
return MovedThings.Refused(new Answer("$p won't fit in $P.", sword, bag));   // a handler
act.Reply(thor, answer);                                                     // whoever runs it
act.RoomIsTold(thor, "$n opens $p.", bag);                                   // a line of its own for the room
```

An `Answer` can also have what the room sees of the same things (`RoomSees`), and what was typed goes in as `Typed`, which is
`$t`. All codes are filled in at once, so a "$n" in a name or in what was typed stays as it is. What nobody did, such as a
portal that closes, is told with `act.EveryoneIsTold`.

`ThingRuleTests` has the list of the methods that may read a short description: `Eyes`, lists of things, staff commands and the log.

### An attack skill is a file

Kick, bash, backstab, circle and [disarm](intents/69-disarm-from-a-file.md) have no classes
([kick and bash from files](intents/60-kick-and-bash-from-files.md)). `SkillRegistry` binds a file with `onHit` to its effects once, as a `ContentSkill`, and one runner, `ContentSkillAttack`, uses it for whoever
types or triggers it. The runner, the reader and the shared command know no skill and no kind of effect, and
`EffectRuleTests` guards that. The runner works everything out before anything happens.

What a skill `requires` and what it `checks` are two lists, since they fail in different ways. A requirement refuses: nothing
happens, and nothing is paid. A check that fails makes a miss: the fight starts, unless the file says it doesn't, and it costs the wait. The checks are asked
in order, and the first that fails decides ([backstab from a file](intents/65-backstab-from-a-file.md)). A check only answers;
what it costs is paid once the whole use is worked out, and it says itself whether its user can still learn from the miss, so
`ContentSkill` knows no kind of check.

A requirement never asks who sees what. Whoever asks a skill `WhyNotOn`, the runner or `TriggerOrBlow`, hands it what the user
sees the victim wield (`Things.WieldedBy`), so someone blind disarms nobody, whether they typed it or a trigger did it.

Using a skill has the two steps an effect has. `Prepare` asks the checks and works out the effects, and gives a
`PreparedUse`; applying that pays, starts the fight, hurts and tells. So a skill can be an effect of another: `use_skill`
prepares the other skill when it is prepared itself, and applies it when it is applied, and nothing has happened before both
are worked out ([circle uses backstab](intents/68-circle-uses-backstab.md)). The runner doesn't know that one skill uses
another. An effect that names a skill says so (`IBoundEffect.OtherSkill`), and `SkillRegistry` checks the names once every
skill is bound, so the order of the files doesn't matter.

A file's `command` makes a word that players type (`AttackSkillCommand`). `bash` has a command of its own, since it breaks doors
too, and gives the same runner.

### A skill can trigger instead of a blow

The code owns the moment and what may happen; content says what and how often.
`TriggerOrBlow` is the one place, for the first attack of a fight and for every later one
([a skill can trigger instead of a blow](intents/56-triggers.md)). It tries the triggers in
order, and the first whose roll succeeds takes the place of the blow. It names no skill and
doesn't ask who is a mob.

A `Trigger` is a skill and a chance, and the chance comes from one of two places
([skills that trigger by themselves](intents/61-skills-that-trigger-by-themselves.md)):

| Where | `TriggerChance` | For whom |
| --- | --- | --- |
| The body's own `Triggers`, a mob's from its zone file | `Percent`, of 100 rolls | That body. Tried first, in its order, and instead of the skill's own chance |
| `trigger` in the skill's file | `Formula`, which can read how well the attacker knows it | Whoever knows the skill, by the skill's number |

`AttackSkills.Triggers` holds the second kind, found once when the content loads. The fight asks only for
those few whether the body knows them. A formula that fails is logged and counts as a roll that failed.

A trigger is rolled only if something handles its number (`AttackSkills`), the body knows it,
its `WhyNot` has no reason against it, and the body doesn't wait or the skill costs no waiting.
Typed and triggered meet at the skill (`IAttackSkill`), which has the rules, the damage, the
messages and what it costs (`WaitRounds`).

Waiting is one count (`Waiting`) for players and mobs, in rounds. `CombatRound` counts it down
for everyone before anyone attacks. It holds typed commands and triggers, and never a blow.
Dodge and parry are other moments, without triggers so far.

### Every fight starts with an attack

Nothing puts two characters in a fight but an attack ([every fight starts with a blow](intents/59-every-fight-starts-with-a-blow.md)).
`AttackStarter` starts it if the rules allow it, and shows what came of it. A command uses `Start`, which tells the actor why
not. Mob AI and `Helpers` use `StartAsync`, which says nothing when the rules refuse. What the attack is comes from the
caller: `kick` gives its skill, while `kill`, an aggressive mob, one that remembers and a helper all give `TriggerOrBlow`.
Only `kill` costs a wait, and that is in `KillCommand`.

`Helpers` says who joins whose fight. The round asks it after each body's turn, for every body, and doesn't know who has
friends. Whoever is senseless or has just got into position calls nobody. A helper that fails is logged by its own name, and
the next is asked. To give players helpers, change `FriendsOf` there.

### The round is the same for every body

`CombatRound` goes through five passes, and in each everyone in a fight gets one turn
([one round for everyone](intents/58-one-round-for-everyone.md)). It asks nowhere who is a mob, and names no skill
that triggers. `AttackPass` says what each pass takes, so another extra attack is one more line there.

There is no list of fighters. Each body has an `InFight`: its opponent, when it joined and the passes it has yet
to lose. Whatever sets `Fighting` keeps the order right by itself: whoever joined last goes first, another
opponent keeps the place, and the end of the fight clears the rest.

What someone did to you costs passes (`ICombatant.LosePasses`), and what you did yourself costs waiting. A skill that
knocks its victim senseless says how many passes after its damage, and the round needs no change for it.

### Every death ends the same way

What is read of a blow that kills belongs to the blow: a `DamageType`, a skill's file or a spell. What follows belongs to
`CombatDamage`, whatever the cause: `Kill` tells that someone is dead, and `DeathCry` is what the room and those next door hear
([deaths and misses](intents/63-deaths-and-misses-read-as-legacy.md)). Neither knows what killed them, and the cry doesn't
ask who died. The rooms around are found from the room it happened in, since the one who died has left it when the
messages are sent.

## Run what we validated

Declare a field, its permitted inputs and its default once. Bind content against that
declaration and use the bound values at runtime. Send old formats through an adapter
into the same checks. Give startup and `--validate` the same rules and identify errors
at the field the builder wrote.

**Validate every definition and keep the game playable wherever possible.** Check
every element of a readable collection, including nested entries. Report unknown
fields, duplicate keys and IDs, invalid values and broken references as errors.
Distinguish a recognized legacy feature awaiting implementation with a warning.
Include the source file, definition ID when known and field path. A misspelled
optional field must never silently select a default.

Startup and `--validate` should report the same findings. At startup, log a prominent
summary with error, warning and disabled definition counts and tell the operator
how to run `--validate`. That command checks all independent inputs, reports the
details and returns a nonzero exit status for errors without starting the game.
Warnings alone allow verification to pass.

Isolate failures at the smallest safe boundary. Skip an invalid equipment bonus
while keeping the item and its other bonuses. Disable an entire spell if a required
effect or defense is invalid. Preserve learned spell IDs through save and reload.
Continue checking other files when one cannot be parsed. Keep fatal configuration
checks where safe recovery has yet to be established. In particular, broken startup
formula checks and required class, race and progression checks remain fatal, and so are
two abilities that share a number, name or slug: neither file is the wrong one to keep.

This is the target policy. The spell files follow it
([spell content validation](intents/26-spell-content-validation.md)): their reader owns
each file's version and shape, JSON types and unknown or repeated fields; the adapters own the old
formats; an effect's declaration and binding own its fields, stats and defaults. No spell is
written in code, and the reader, the registry, casting and the commands name none
(`SpellRuleTests`). Other content types still need the same treatment.

Try to make validation and execution disagree. A stat getter can return a different key
from its initializer. A default can be invalid even if every current spell overrides it.
A formula can take a different branch at level 20 than it did in the startup sample.
Check a number against its limits before making it whole, or 2147483647.5 passes as an int.
A word with a meaning of its own, such as a save of `none`, must be one no definition can take.
Test the declaration, the inputs and the actual result where each becomes knowable.

## Organize content for builders

Put game rules under `content/rules/` and world definitions under `content/world/`
as formats migrate. Discover files recursively within each content type's root.
Use stable IDs for references. Moving a file between subdirectories changes no
gameplay. Report all conflicting sources for a duplicate ID and never choose by
file order. Read existing formats through adapters into the same validation.
The [content schema](content-schema.md) describes the layouts supported today.

Spells and skills use individual files ([spells](intents/27-individual-spell-files.md),
[skills](intents/32-individual-skill-files.md)) under `rules/spells/` and `rules/skills/`.
`ContentDiscovery` owns which files a content
type's folder holds, in ordinal order of their paths, and which places it couldn't look
into. It reads no file, follows no link, skips names starting with a dot, tells a `.json`
name that isn't a regular file without opening it, and knows no content type
(`ContentDiscoveryRuleTests`, `ContentDiscoveryTests`). The reader owns each document's version, shape, ID
claims and findings. Registration, casting and saves know nothing of files. Each
document carries an integer `version`; a reader refuses one it doesn't know instead
of guessing from its shape. Skills and the classes' `training` also use the shared `JsonFields` helpers for written-key
handling, while each reader keeps its own content policy. The rest of the classes, races and progression keep their current
readers. They are read after the skills and spells, which the classes name.

The individual files are also the [ability catalog](intents/34-ability-catalog.md).
A builder lookup (`AbilityCatalog`, one per kind, slugs as written) returns a typed
ID even when the ability is planned or disabled. What an administrator types goes
through `AbilityLookup`, over both catalogs: a number, slug or full name, in any case,
gives one entry with an `AbilityId`, whatever the kind. `ContentLoader.AbilityClashes`
checks every file's claims by the same texts (`AbilityLookup.Texts`), so startup
allows nothing the lookup can't tell apart ([skillset](intents/40-skillset.md)). The skill and spell registries validate implementations
and expose playable entries with active status. `AttackPass` owns the four
extra attacks, and `CombatRound` gives the IDs the skill registry recognizes as implemented.
To add another planned ability, supply one identity-only file.

Telling a regular file from a named pipe without opening it needs the file's type,
which .NET doesn't give. `ContentDiscovery` calls `SystemNative_LStat` in
`libSystem.Native`, the runtime's own native library, and reads only the mode, the
second 32-bit field of its status record, in values that are the same on every Unix.
It is internal to .NET, accepted by the owner for now. A failed call, or a runtime
without the entry point, tells the entry as `can't be looked at` and doesn't read it,
so a change in .NET shows as every spell file failing discovery, not as a crash or a
blocked start (`ContentDiscoveryTests.TheLook_AtAFileThatIsntThere_SaysWhy`,
`WhatIsntARegularFile_IsTold_WithoutBeingOpened`). If a .NET changes it, call
`lstat` from libc with each platform's layout instead, or use a public API should
.NET add one; keep those tests.

## Decide what a failed action can change

Trace one failure through the whole command. A caster losing concentration pays half
mana by design. A builder's formula failing after concentration succeeds is a different
case. Decide which costs, waits, messages and state changes belong to each outcome.
For a bad duration, a useful test starts with a working buff already on the caster.
The existing buff, mana and proficiency should stay intact. The caster should hear
that the cast failed and be able to issue the next command.

**A formula always ends.** `FormulaEvaluator` owns one limit for every formula: a count of
interpreter instructions and a depth of calls, checked inside the interpreter, so the work
itself stops and the next evaluation starts clean. A failed formula is a `FormulaEvaluationException`
with its name and reason; a fault of the game's own while one runs stays what it was. Each
caller decides what a failure leaves: casting keeps only the wait, a saved affect is
dropped, a kill gives no experience, a fight's swing ends, and any other command tells the
player and goes on (`InputPulse`). A new formula slot needs none of this written again
([formula limit](intents/29-formula-limit.md)).

**A formula's number is a whole number or a failure.** `FormulaEvaluator` also owns whether a
number a formula comes to can become the int the game uses: both `EvaluateInt` calls check it
(`WholeNumber`) before they make it whole toward 0, so a skill, an effect, a level gain or the
check at startup writes no range code of its own, and none takes the raw number from
`EvaluateNumber` to make whole itself (`FormulaNumberRuleTests`). No number (0/0, 1/0) or one
even a fraction beyond an int fails as a `FormulaEvaluationException`, through the same callers
as a formula that never ends; it is never clamped, wrapped or worked out again. A field adds only
its own least value, such as 0 for damage and a duration; gameplay limits, such as a heal below
0 restoring nothing, stay with the game ([numeric range validation](intents/30-numeric-range-validation.md)).

Resolve values that can fail before committing the changes that depend on them. Roll
once and use the result. A second evaluation can turn a checked roll into a different
one. Keep the decision about costs in casting and the meaning of duration in the effect.

## Character design target

Use one abstract `Character` with two direct, sealed subclasses,
`PlayerCharacter` and `MobCharacter`. This lets a player save require a
player at compile time. Composed objects own shared gameplay rules. Adding
a new shared action should require no edits to either subclass.

Retire `ICombatant` when `Character` can serve its callers. Preserve the
intent of `CharacterRuleTests` throughout. Shared commands, skills and spells
must work without depending on either concrete subclass or a connection.

### What a character knows is one store

`AbilityStore` owns how well a character knows each skill and spell, when each last
improved, the limit of 100 and the rule for improving
([one ability store](intents/39-one-ability-store.md)). It takes an `AbilityId`, a union
that a `SkillId` or a `SpellId` becomes by itself, so a command that grants or lists
abilities needs no branch per kind. Casting still takes a `SpellId` and a skill its
`SkillId`. Skill 333 and spell 333 are two abilities to the store, though the content
may not define both. An empty `AbilityId` is refused.

Only two places ask which kind an ability is: `CharacterMapper`, since a saved row says its
kind, and `MobInstance`, since a mob knows every spell at 100%.
`AbilityStoreRuleTests` fails if another does, or if a character gets a skill or spell
version of these methods again.

Players and mobs fill their store through the same method, `AbilityStore.Load`, as they enter
the world. Only the source differs: a player's skills come from the database, which holds what
has happened to them, and a mob's from the content, its class (`content/mob-classes/`) and its
own file ([a mob's skills](intents/54-mob-skills.md)).

The database keeps the store as one row per ability, `CharacterAbilities`
([ability rows](intents/41-ability-rows.md)). The database refuses a bad row, so loading has
no code for one. A save changes the rows it read (`Character.SetAbilities`) and writes only
those that differ. Never call `Update` on a character the same context has read: it would take
a new ability row for a stored one. The server doesn't start on a database with characters
from before these rows (`OldCharacters`).

### A character gets up by itself

The character keeps its hit points and position in step when hit points are restored
([regain consciousness](intents/46-regain-consciousness.md)). Whatever restores them, a spell, the
game hour or a potion one day, calls `ICombatant.RestoreHitPoints` with an amount and the effective
maximum, and says nothing about position. It answers whether they came round, and the caller shows
`RegainConsciousness.Messages`. Damage has its own rule, `CombatCalculator.UpdatePosition`, since it can
also put someone down. `HitPointRules` holds the limits both use.

Neither gets a conscious player up from the ground or from sleep. In a fight two things do
([bash keeps you down](intents/57-bash-keeps-you-down.md)): the start of the fight
(`CombatCalculator.SetFighting`), so whatever starts one goes through it, and their own turn in
`CombatRound`, which it costs them. A hit that knocks its victim down gives `CombatDamage.Apply` the position they
fall to, and never sets it itself: the fall comes after the start of the fight and before wimpy.

Someone knocked down to `Stunned` with hit points left gets up the same way, on their own turn, or when the fight ends
(`HitPointRules.CanGetUp`). Another hit doesn't get them up, and in the fight neither does `wake` or getting hit points back:
their hit points aren't what keeps them down. Only hit points at 0 or below keep someone down after that.

### Dying ends in death or with help

A player below stunned loses hit points every game hour until they are dead or someone helps
([dying](intents/47-dying-is-a-countdown.md)). The game hour decides that (`GameTickService`), through
`CombatDamage.HurtSelf`; restoring hit points and damage know nothing about it. `Dying.Is` says who
it is about. Nothing a dying player does, or doesn't do, may save them: `quit` kills, the idle count
leaves them in the game, and only a server shutdown has them back with 1 HP. A new command that
moves someone or takes them out of the game must ask for their position, with `PositionCheck`.

Every death of a player goes through `PlayerDeath`, which takes them out of the game at once
([death](intents/49-death-leads-to-the-main-menu.md)). It makes them what they come back as, with 1 HP in
the temple, and only then hands them to `IWayOut`, since they are saved as they leave. That is all combat
knows about leaving. They have left before anyone is told, so nothing may hurt or change them after the
damage, and whoever sends the messages of damage someone does to themselves gives `ActMessenger.Send` the
room it happened in.

## Keep identity across time

Each live character is an individual. Two guards spawned from one definition
have separate memories. A guard remembers an attacker by persistent player
character ID across logout and login. A replacement guard starts with no
such memory. Reconnecting before extraction restores control of the same
live character, including changes made while linkless.

`PlayerState.Id` is the saved character's ID ([character ID](intents/43-character-id.md)), and
anything that remembers a player stores that. The connection's number stays in Server, for the
log. Saving belongs to the character: the save queue takes the player and nothing else, and the
tick saves the players in `WorldPopulation`, whether or not they have a connection.

A character is in the game once ([one session](intents/38-one-session.md)). A new login
takes over the live `PlayerState`: only its connection changes, and nothing is loaded.
A connection cleans up only while the character is still its own. An online character can't
be deleted.

`Departures.Leave` is the one way to leave the game, with or without a connection
([idle and leaving](intents/45-idle-and-leaving.md)): out of the room, save, then offline. Only a
save that worked takes a character offline. Until then a login gets the live character back, which
calls the leaving off and asks for a new save, and the tick tries again. They are online but in
no room, for as long as saving fails, so code that wants someone in the world asks
`WorldPopulation`, not `ConnectionRegistry`. Only a shutdown that runs out of time gives up on a
save.

A character leaves the game only when the player quits, dies or has been idle for long, or the server
shuts down ([linkless](intents/44-linkless.md)). A connection that ends in any other way, a crash of our
own code included, only loses the link: the character stays in the world and online, fights on
and can die. A new way for a connection to end is therefore a lost link unless it is named as
leaving. Whether someone has a connection is asked through `ICharacterOutput.IsConnected`, and
only by what shows it to players, never by combat, affects, regeneration, mobs or death.

A connection can play several times ([main menu](intents/48-back-to-the-main-menu.md)). `quit` leads to
the main menu once the character has left the world and the first try to save is done, and so does death,
by way of RETURN; every other end closes the connection. `ConnectionContext.LeadsTo` says where an end
leads, and a new one that should lead somewhere sets it there. A `ConnectionContext` is one time in
the game, while the `TelnetSession` and the login last as long as the connection. Each time reads the
character in a database context of its own, since one that has read them before gives them as they were
then. Lines typed after the quit go to the menu; those typed before a dead player reads
"Press RETURN" were for the fight, and `TelnetSession.DiscardInput` throws them away.

The idle count is the character's too, the same with and without a connection. `IdleCharacters`
owns what it leads to: Limbo, and later out of the game. `PlayerState.Fighting` starts the count
again when a player goes from no opponent to one, so combat and mobs know nothing about it.

Control can change without changing either character. Losing the connection
while switched releases the mob to its AI and leaves the original player
character linkless. These are [design targets](vision/game-architecture/characters.md).

Use stable IDs for [learned spells](intents/19-spell-id.md) and
[learned skills](intents/36-learned-skills-by-number.md). A missing definition can
make either unavailable while the character still remembers it.

A name means one account or one living character, whatever its case. `CharacterNameRule`
owns who may use a character's name, also after it is deleted
([unique names](intents/37-unique-names.md)). Each connection has its own database context for the login
and the menus.

An **effect** is what happens on use. An **affect** is what remains on the character.
Bless contributes two bonuses with one timer. Its source identifies what is active.
Its origin records what last gave it. Gear and affects each supply their own bonuses.
The stat combines them and applies its limits. Displaying two rows never requires two timers.

Save the remaining time and the inputs needed to reconstruct the affect. Use today's
definition for fixed bonuses and messages. Login must work before the first cast,
without spending mana, rolling again or announcing a cast.

A saved affect loads if the game can use it, and is dropped with a warning otherwise
([unusable affects](intents/42-unusable-affects-dropped.md)). An affect ends by itself, so
keeping one for later isn't worth the code that must then stop it from returning after it
was replaced. What a character learned took long and is kept, even without a definition.

Apply balance changes prospectively. A new gain formula affects the next level-up.
Keep points already earned. Apply caps when reading effective values so a temporary
limit never overwrites a character's stored abilities.

Test a sequence that could bring old data back by mistake. Load an affect the game can't
use, give a new one from the same source, let it end, save and reload with the definition
mended. Nothing may come back.

## Reviews behind these examples

- [Stat registration #179](https://github.com/xergon85/EliteMUD-CS/pull/179#discussion_r4921371190)
  and [effect fields #182](https://github.com/xergon85/EliteMUD-CS/pull/182#discussion_r4937224525)
  show two ways a check can accept something different from what runs.
- [Equipment #180](https://github.com/xergon85/EliteMUD-CS/pull/180#discussion_r4922562775)
  shows how one malformed bonus could hide a whole zone.
- [Active affects #181](https://github.com/xergon85/EliteMUD-CS/pull/181#discussion_r4927687771)
  and [Armor and Bless #183](https://github.com/xergon85/EliteMUD-CS/pull/183#discussion_r4939207871)
  show why a save test needs to cover replacement and missing inputs.
