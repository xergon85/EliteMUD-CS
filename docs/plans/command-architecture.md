# Finish the command migration

[Tracking issue #102](https://github.com/xergon85/EliteMUD-CS/issues/102) · Partly implemented

A player should be able to rely on the same abbreviation as more commands arrive.
A mob performing the same action should face the same rules. See
[who owns each decision](../architecture.md#put-each-decision-where-every-caller-needs-it)
for the split between command, target finder and action.

## Adding a command today

1. Read the legacy handler and its entry in `interpreter.c:116` onwards. Record
   the target order, refusals and what the actor, victim and room see.
2. Start with a typed line through `TestGame.Type`. Cover the success case, a
   refusal and a mob actor where applicable. Keep existing aliases working during
   a port unless the job explicitly changes matching.
3. Put the name, checks, behaviour and messages in **one file per command** in
   Application. The [December decision](../intents/01-command-handling.md)
   supersedes the earlier proposal to group commands in family classes.
4. Use `[Command]` and `ICommand.Run(CommandContext)`. The server discovers the
   class. Send output through the context or `ActMessenger`. The command runs
   under the game state gate. Leave session control and database work to Server.
5. Use [shared targeting](../intents/05-finding-a-target.md) where matching agrees.
   Check ambiguity, fill words and numbered targets before replacing a parser.
   A command needing the same action as another calls the shared action directly.

The Server router still resolves registered verbs and aliases. Converted commands
coexist with older handlers. Preserve [personal aliases](../intents/07-personal-aliases.md),
[waiting](../intents/10-typed-during-wait.md) and [chaining](../intents/13-chained-commands.md).
Expand aliases before splitting the chain. Check the command behind an alias
when deciding whether it may run during a wait.

## Agreed destination

The November design calls for an ordered C# table in Application. The first
command intent deferred the full table. Use the existing discovery path until
the [interpreter](https://github.com/xergon85/EliteMUD-CS/issues/124) and
[matching change](https://github.com/xergon85/EliteMUD-CS/issues/125) land.

- Bring over all 513 legacy names together. Each row specifies the name, minimum
  position and level, action and any subcommand. Reserve unfinished names so
  implementing one later cannot steal a familiar abbreviation.
- Follow `interpreter.c:870,914–933`. A leading punctuation command takes one
  character. For words, choose the first prefix match the actor's level permits.
  Skip higher-level rows. Distinguish an unknown word from an unfinished command.
- Centralise common checks in the interpreter. Preserve the order of disabled,
  frozen, unimplemented and position checks. Keep admin access enforced while
  [character permissions](https://github.com/xergon85/EliteMUD-CS/issues/11)
  replace the account policy. Never expose an admin action via an abbreviation.
- Several names can select one action. Skills use ordinary rows. A single
  `cast` row delegates spell lookup and casting. The table knows no effect kinds.

### Player-visible changes to test at the switch

| Input | Intended result |
| --- | --- |
| `f`, `fl`, `fle` | Select `finger`, `fly` and `flee` respectively, even while the first two are unfinished. |
| `ex`, `exa` | Select `exits` and `examine`. |
| `go north` | The prefix selects `gossip` with argument `north`. |
| `bs`, `me`, `reset` | Retire these built-in aliases. Check `ba`, `:` and an authorised `zr`. |
| `shout`, `affects`, `search` | Preserve these deliberate additions. |

Test the same prefix at different access levels and with a personal alias.
Try the changes in a live session before migrating further command groups.

## Remaining work and dependencies

The issue numbers below identify work areas. Check the implementation first.
Several commands moved individually while their larger issues stayed open.

| Work | What to preserve or finish |
| --- | --- |
| Fixtures and shared parsing (#123, #126) | Exercise the real input path. Extend target scopes as commands need them. |
| Movement and looking (#127, #135) | Share movement and looking with automatic entry, recall and forced movement. Check leave and arrival messages. |
| Positions and communication (#128, #129) | Check refusals, recipients, wait behaviour and exactly one broadcast. |
| Information (#130) | Check remaining adapters such as `examine` and the `score` gaps below. |
| Doors, portals and items (#132, #131) | Test door names and directions, `all`, `all.x`, `2.x` and nested containers. |
| Combat and casting (#133, #134) | Keep target selection separate from attack and spell rules. Exercise both player and mob actors. |
| Admin and bridge removal (#136, #137) | Check access before and after the port. Remove the old router and adapters once every caller has moved. |

### Score display gaps

Carry these cases into the [information command work](https://github.com/xergon85/EliteMUD-CS/issues/130).

`ScoreCommand` still reports age 17, zero time and weight, and a standing
position. Use actual position first. Check age and elapsed play time across a
reconnect, and weight with items in containers. Compare `act.informative.c:1057–1250`
before adding conditional lines for worship, quest points, hunger, thirst,
drunkenness, visible affects and player flags. Some require new game data.

### Socials and scripts

- [Socials #138](https://github.com/xergon85/EliteMUD-CS/issues/138) share one
  action. Import names, level and position, victim constraints, hide flags and
  messages. Use `TargetFinder` and `ActMessenger` for delivery.
- For specials (#139), consult the room, its mobs, its objects, worn equipment
  and inventory in order before running the action (`interpreter.c:1172`).
  Match by command name. The first special that handles the command ends dispatch.
- Keep event listeners separate from interception. Raise movement, speech and
  look events where the action occurs so a mob or forced move can trigger them.

Retire this plan when the shared interpreter has replaced the bridge, the
compatibility cases are covered and outstanding work has a tracked home.
