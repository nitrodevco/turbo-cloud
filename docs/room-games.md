# Room Games

The games a room's furni plays: Battle Banzai, Freeze, Football, and the tag games (ice tag,
roller skating, bunny run). This page says how they fit together and what is built. The game
centre's plugin games are a different system ([Games](plugin-games.md)).

## How the games relate

- **Battle Banzai and Freeze share one game.** A room has one `RoomGameSystem`: one set of team
  colours, one score per colour, one running game. A player who joins green through the Freeze
  gate is counted on the Banzai green gate too, and both games' scoreboards show the colour's one
  score. There is no game instance per game type, and none is to be added.
- **Football is on its own.** A ball through a team-coloured goal raises the football scoreboards
  of that colour and nothing else. Those boards are counters a player clicks up, down or back to
  0; no game counter starts, ends or resets them.
- **The tag games are on their own.** No teams, no score, no counter. Only a game with a pole in
  the room has anyone who is "it".

Checked on Habbo by hand (2026-12-11): the shared game and football's independence. Captured
from the official client: how a football moves (2026-12-13, *How a football moves* below), and
the counters, Banzai and Freeze, played through wired (2026-12-24 and 25, `qlab-ctx30` to
`ctx51`, [Wired Stacks at Runtime](wired-stacks.md)). Everything else about Football and tag comes
from Arcturus Morningstar's source, and is marked as inference where it is written.

## Counters and the game they own

There are three kinds of counter (`GameCounterKindsTests`):

| Kind | Logic | Furni | Runs the room's game |
|---|---|---|---|
| Counts down | `game_timer` | `bb_counter`, `es_counter`, `fball_counter`, `fball_c26_standlesscounter` | yes |
| Counts up | `game_up_counter` | `wf_game_upcounter1`, `wf_game_upcounter2`, `fball_c26_counterup`, `fball_c26_standlesscounterup` | yes |
| Counts up | `up_counter` | `wf_upcounter1` | no |
| Counts up, shows no time | `hourglass_counter` | `wf_upcounter2` | no |

To the client they are all one thing, `furniture_counter_clock`, but the Hourglass Counter
(`wf_upcounter2`): a multistate furni whose state is where its clock is (0 at rest, 1 running,
2 held), and which a click while it runs puts back to rest
([Wired Furni](wired-furni.md#counters)). The furni of a kind share one
logic, so their start, hold and reset are the same. Which logic a furni runs is its
definition's `logic` column, which the furni library sets by `StockFurnitureLogics`, on import
and in its logic fix. A counter
that counts down goes through the times its definition's custom params list
(`30,60,120,180,300,600` in Habbo's furnidata); with none it has the one time
`GameDefaultDurationSeconds`. A football counter does nothing to football; it runs the room's
game like the others. A room may hold any number of them: Habbo placed a third
`wf_game_upcounter1`, a second `wf_game_upcounter2` and three football counters in a room
that had one of each wired kind (official client capture 2026-12-21), and ours sets no limit
either.

Every counter that runs the game works the same:

- **The counter that started the game last owns it.**
- **Using the owner while it runs pauses the game**, without scoring it; using it again resumes.
  A paused game takes no play: no tile is coloured, no snowball thrown, and a point wired gives
  is lost.
- **Only the owner ends the game**, and the game is scored then: when the owner runs out, is
  stopped by wired, is reset or is picked up. The other counters never do. The game also ends by
  itself once there is nothing left to play for (below).
- **Starting another counter takes the game over.** Scores and the field go back to the start,
  the game goes on, and the new counter owns it. The old one keeps counting and no longer means
  anything to the game.

What Control Clock does to a counter, the same for one that counts up and one that counts down
(`FurnitureClockLogic`):

| Control Clock | At rest | Running | Held | Stopped |
|---|---|---|---|---|
| Start | starts | ends its game and starts a new one | the same | starts a new one |
| Stop | nothing | ends the game, keeps the time | the same | nothing |
| Pause | nothing | holds the time and the game | nothing | nothing |
| Resume | nothing | nothing | goes on with both | counts on from there, for no game |
| Reset | nothing | ends the game, back to rest | the same | back to rest |

A counter counts on the room's 500 ms beat, and the first beat after a start is half a second
already. By hand a reset does nothing while the counter runs. Toggle Furni State starts a counter
that does not run, as Start does, and leaves one that runs alone; a write to `@state` does
nothing.

### When the room sees it

Habbo's game keeps to the same beat (`RoomGameSystem.SendGameFurniOnBeat`). A state is set and a
trigger fires at once, and the tiles, gates and scoreboards that changed go to the room together
on the next beat. An avatar's step falls on the beat, so what a step changes goes out with it, and
on one beat avatars step before counters count: a step that locks the last tile ends the game
before its counter counts again. The sphere alone is sent at once.

### A game that ends before its time

- **Banzai:** the lock of the last free tile scores and ends the game, as in Arcturus Morningstar
  (`BattleBanzaiGame.run`). A locked tile never changes, so there is nothing left to do.
  The winner's tiles then flash for five seconds, as after any other end, but for one case: in a
  game that began while the last one's finish still ran, the lock of the last tile leaves the
  field dark at once (`qlab-ctx45`, `ctx50`; 3 of 3).
- **Freeze:** one team is left of several, or nobody.
- **Both in one room:** the game goes on until both are decided.
- The counter that owned it stops at the time that was left, as Control Clock's Stop leaves it:
  a start is a new game with the time that was chosen, a resume or a use counts the rest for no
  game, and a reset shows the chosen time.

## Banzai's pyramid and sphere

Two Banzai furni take no part in the scoring (`BattleBanzaiSceneryTests`):

- **The pyramid** (`bb_pyramid`), and Freeze's geyser (`es_geysir`), which is the same furni
  under another look, is a gate nobody opens: closed at 0, open and walkable at 1. It
  changes by itself, whether a game runs or not. As Habbo's does (official capture 2026-12-13,
  four pyramids and two geysers over ten minutes, on `FurnitureBattleBanzaiPyramidLogic`):
  - The furni data's `10,8,20,12` are its times in half seconds: open at least 10, closed at
    least 8, and up to 20 and 12 more. So it is open 5 to 15 seconds and closed 4 to 10, each
    half second of those as likely as another (202 open times, 204 closed; none outside). Each
    one keeps its own time: six side by side never changed together for long.
  - One just placed is open (8 of 8), for an open time.
  - It does not close on someone standing in it, however long: 185 seconds in one trial. It
    closes on the tick they start to step off (2 of 2), and goes on from there.
  - Closed, it takes no walker: a click on it from the next tile moved nobody.
  - **Ours, not seen:** what it shows when a room loads (closed, then its closed time), and one
    that someone leaves by the door or a teleport closes within half a second.
- **The sphere** (`bb_apparatus` and its rare ones) shows the game (`qlab-ctx45` to `ctx47`):

  | State | When |
  |---|---|
  | 1 | from a game's start, while no team leads |
  | 3 | while the owning counter holds the game |
  | 2 | once a held game with no leader goes on |
  | 10, 11, 12, 13 | red, green, blue or yellow leads; of two with one score, who reached it first |
  | 20, 21, 22, 23 | that team led when the game ended, until the next start; one placed in between shows it too |
  | 0 | no game was played, or nobody scored in the last one |

  A game furni hears of a hold and of going on as `RoomGameChange.Held`.

**Wired cannot change a game's furni.** Toggle Furni State and a write to `@state` do nothing to
the tiles, the ice blocks, the gates, the scoreboards, the exits and the sphere, whether a game
runs or not (`CanChangeState`; `qlab-ctx30`, `ctx31`, `ctx35`, `ctx37`).

## Build plan

Every phase is built: counter ownership and pause with the wired tests for Banzai scoring
(phase 0, `GameCounterOwnershipTests`), the base the games share (phase 1), and the four below,
held by `FootballTests`, `FootballGateTests`, `TagGameTests` and `FreezeGameTests`.

### Phase 2: Football

- **The ball** moves as Habbo's does: *How a football moves* below. In short: a walk that ends
  on it kicks it 6 tiles (the first number of the ball's custom params), a walk through it
  dribbles it, a double click from beside it rolls it 3, it slows as it goes and turns off what
  shuts its way.
- **Goals:** entered only from the front. A goal waves the kicker, counts `FootballGoalScored`
  for them and `FootballGoalScoredInRoom` for the room's owner, and adds 1 to the scoreboards of
  the goal's colour.
- **Ice hockey puck** (`es_puck`): the football to the client (`furniture_pushable`), so it is
  played as one, goals included: kicked 9 tiles, and it slides (*Pushable furni* below).
- **Hockey scoreboard** (`hockey_score`, `HockeyScoreTests`): a board counted by hand, no part
  of any game or team. It is on (0 to 99) or off (-1). The same three clicks as a football
  scoreboard: 2 adds, 1 takes away, 3 (a double click) turns it on or off, and turned on it
  shows 0. Each is done from a tile beside it; from further away the avatar walks there first,
  as to a floor switch, and a player who walks elsewhere on the way drops the click.
  It goes round as a football scoreboard does: 99 and one more shows 0. Inference: a board
  that is off counts nothing.
- **Scoreboards:** 0 to 99, wrapping. The client's clicks (`FurnitureHockeyScoreLogic.js`): 2
  adds, 1 takes away, 3 resets. Arcturus reads 1 and 2 the other way round; the client's own
  names (`inc`, `dec`) are followed.
- **Gate:** keeps a male and a female kit (the existing `clothing_change` logic, which is the
  client's `furniture_clothing_change`; any furni of that client logic gets it, and Habbo's
  only one is `fball_gate`). Walking in swaps the parts its definition's custom params name
  (`ca-cc-ch-lg-sh-wa`; head and hair stay; a definition naming none swaps nothing); the next pass takes the
  kit off. The kit is worn in the room only and never saved, so leaving the room or
  disconnecting ends it with nothing to restore. Arcturus saves the kit and restores the old
  look on those events. The player's own session (me menu) keeps showing their saved look.

### How a football moves

Captured from the official client (WIN63-202611201617) on 2026-12-13 with `fball_ball` in a
room of the hotel, through QX: the walker's `UserUpdate`s and the ball's `ObjectUpdate`s, timed
as they arrived. Every case was run at least twice, the kick in all eight directions.
`FootballTests` pins each of them.

- **A roll of n steps slows down.** With k steps left after a step, the ball slides that step
  at speed k, the last two at 1. Its state is the speed twice over (`55`: the client reads the
  tens as how many times faster than 500 ms a tile it slides, the ones as its frame), and the
  next step comes 500 ms / speed later. A kick of 6:

  | Step | 1 | 2 | 3 | 4 | 5 | 6 |
  |---|---|---|---|---|---|---|
  | State | 55 | 44 | 33 | 22 | 11 | 11 |
  | Then waits | 100 ms | 125 ms | 167 ms | 250 ms | 500 ms | |

  The ball's direction is set to the way it rolls (0 to 7) with every step. Nothing is sent when
  it stops: the state stays 11, and the client ends the animation itself
  (`FurniturePushableLogic.js`, `update`). The first step came 50 ms after the walker's status.
- **Kick, 6 tiles:** the last step of a walk onto a ball that lies still, the way the step goes;
  the same from one tile away or after a longer walk. Stepping off a ball one stands on, when
  that step is the whole walk, kicks it the other way.
- **Dribble, 1 tile a step:** a walk through the ball pushes it one tile on (state 11) as the
  walker steps onto its tile, so the next step lands on it and pushes it again, to the end of
  the walk; a pet walking does the same. The last step pushes it too, it does not kick it. But
  a walk that ends one tile past where the ball lay leaves it underfoot: the first push puts
  it on the walk's last tile, and the last step does nothing (7 of 7 walks; with the ball two or
  more tiles before the end, the last step pushed it in 6 of 6). A walker who turns away leaves
  the ball where the last push put it. Walking more than one step off a ball one stands on
  pushes it one tile the other way.
- **Double click, 3 tiles** (22, 11, 11): from its own tile or one beside it, the way the user
  faces, wherever the ball is from them. From further away nothing happens, and the avatar does
  not walk to it.
- **What shuts its way turns it, and the turn is a step.** A wall or furni it cannot roll onto
  turns it straight back from a straight roll. From a diagonal roll it takes the one of its two
  quarter turns that is open (off the north wall, north-east becomes south-east), either when
  both are (a lone furni met corner-on: 4 turns one way, 3 the other), and comes straight back
  out of a corner. The turn uses up one of the roll's steps and its state, and takes no time:
  kicked north two tiles from the wall, the ball went 55, 44, then south with 22 after the 125 ms
  of the 44. So a ball kicked against a wall beside it comes back five tiles, and a one-tile
  push into a wall moves nothing.
- **An avatar in its way** ends the roll, turns it as a wall would, or lets it through onto
  their tile: 33, 23 and 20 of 76 double clicks with the user themself in the way. We draw 45,
  30 and 25 in a hundred, from the ball's custom params (*Pushable furni* below). The kicker
  counts like anyone else: a ball that comes back off a wall at them stopped or turned again.
- **Ours, not seen:** the first step of a roll is taken on the room's next timer pass, not 50 ms
  on. A ball shut in on every side stops. The same last step onto a ball
  someone else has just pushed is read as a dribble for 750 ms after the push. What a furni
  with a surface, a height or a goal does to the ball is still Arcturus's (below).
- **Not explained:** once, a ball coming back off a wall at its kicker, who was mid-step onto
  that tile, waited the 167 ms of the step it lost and then rolled on through them (1 of 6; the
  other five stopped).

Still Arcturus's, an inference:

- **What stops it:** furni nothing stacks on, a surface more than 1.65 above the ball.
- **Goals:** a ball comes in only by the front.

### Pushable furni

To the client the footballs, the pucks and a few others are one thing, `furniture_pushable`,
and they run one logic, `pushable` (`FurniturePushableLogic`). Which furni runs it is its
definition's `logic` column: `StockFurnitureLogics` names it for the stock balls and pucks,
which the furni library gives them on import and in its logic fix, and the gamedata import
gives it to anything whose asset says `furniture_pushable`.

| Furni | Custom params | Kick | Double click | Turns to face its roll | A turn is a step | Past an avatar |
|---|---|---|---|---|---|---|
| `fball_ball`, `fball_ball2` to `6`, `yarn`, `wildwest_weed`, `xmas_c18_snowfootball`, `wisp_c23_lilwisp`, `disco_c26_glitterball` | `6,1,0.5,0.5` | 6 tiles | 3 | yes | yes | 25 in 100 |
| `bw_bball` | `4,1,0.5,0.1` | 4 tiles | 2 | yes | yes | 1 in 100 |
| `es_puck` | `9,0,0.2,0.8` | 9 tiles | 4 | no | no | 64 in 100 |
| `bb_puck` | `6,1,0.5,0.0,0.8` | 6 tiles | none | no | no | never |

The hockey puck, the beach ball, the tumbleweed and the Banzai puck were captured on Habbo on
2026-12-13 as the football was (*How a football moves*), each beside the football in the same
room: a kick, a kick after a walk, a walk through, a walk ending one tile past, a double click,
a step and a walk off it, a kick at a wall and a diagonal one, then each kick seven times over.
All of them slow down by the football's rule, dribble, stop underfoot and are kicked off as it
is. What differs is in their custom params:

- **The first is the tiles of a kick**, and the roll starts one speed under it: the hockey puck
  `88, 77 .. 22, 11, 11` (62, 71, 83, 100 ms .. between steps), the beach ball `33, 22, 11, 11`.
  A definition that names none has 6.
- **A double click rolls it half of that, rounded down:** 3 the football, 2 the beach ball
  (`11, 11`), 4 the hockey puck (`33, 22, 11, 11`).
- **The second is 0 for the hockey puck alone, and it alone slides:** its direction stayed 0
  whichever way it went, and a turn off a wall cost it no step (kicked north-east two tiles
  from the wall it went all nine, 7 of 7; the football and the beach ball lost one, 7 of 7).
  That the 0 is what says so is an inference: no other furni has one.
- **The fourth is how readily it goes past an avatar.** Double clicked into the user, the
  hockey puck (0.8) went through 11 times of 16, turned 2 and stopped 3; the beach ball (0.1)
  went through once, turned 6 and stopped 9; the football (0.5) 20, 23 and 33 of 76. We take the
  square of the number as the chance it goes through (64, 1 and 25 in a hundred) and, of the
  rest, stop it 60 times in a hundred and turn it 40 (3:2, 9:6 and 33:23 seen). The square is
  an inference that fits three furni; a definition with no fourth number has the football's.
- **The third (0.5, the hockey puck 0.2) is not known and not read.** Nor is the Banzai puck's
  fifth.
- **All but the Banzai puck are played as a football** (phase 2 above), goals included.
- **The Banzai puck** is told by its definition's extra data,
  `{"pushable":{"PlaysBanzai":true,"StepMs":150}}`, which `StockFurnitureLogics` holds and the
  imports and the furni library's fix give it. As Habbo plays it in a game (official capture, on
  `FurniturePushableLogic`): every walk onto it kicks it, nobody uses or dribbles it, it rolls over the field and each tile
  it lands on is a step of the kicker's team, a wall or an avatar sends it straight back, and
  its state stays 0. Its 150 ms a step is what was read from that capture. Its kick is the 6 its
  custom params start with; the three captured kicks went 5, 5 and 4 tiles.
- **The Banzai puck outside a game, seen 2026-12-13 and not what ours does:** in a room with no
  field it was a football that never turns to face its roll. A kick went 6 tiles at the
  football's times with the states `50, 40, 30, 20, 10, 10` (the speed, and no frame), a walk
  through dribbled it, a double click rolled it 3 (`20, 10, 10`), a turn off a wall cost it a
  step (7 of 7), and the user in its way stopped it 3 times and turned it once, never let it
  through (its fourth param is 0.0). That is the football's slow-down, which also fits the
  100 to 170 ms between steps of the game capture, and a turn that costs a step would make
  that capture's 5s and 4. Ours still steps every 150 ms with state 0 and a free turn: it is
  left until the puck is captured again in a game, on a field.
- **Not explained: a roll cut short.** The first kick or double click of a furni that had lain
  still for some minutes often stopped early with nothing in its way: the tumbleweed after 2 or
  3 tiles of 6 (4 of 4 first kicks, none of 20 later ones), the Banzai puck one tile short on
  its first two (3 of 3 times) and once after 1, the hockey puck once after 2 of 9, the beach
  ball once after 1 of 2. The football never did in any capture. We do not do it.

### Phase 3: tag games

One field logic (`tag_field`) and one pole logic (`tag_pole`), played by the room's
`RoomTagSystem`. The games are told apart by their furni data, not by code: a field's
`customparams` are its four effects and the game's number, a pole's the number.

| Game | Skater effect (M / F) | Tagger effect (M / F) | Pole |
|---|---|---|---|
| Ice tag | 38 / 39 | 45 / 46 | yes |
| Roller skating | 55 / 56 | never worn | no: everyone just skates |
| Bunny run | none | 68 / 68 | yes |

- Stepping on the field puts the effect on; stepping off takes it off.
- **A tag:** the tagger stands still and clicks a tile beside them with a skater on it. Walking
  beside someone does nothing, and there is no wait between tags.
- Each pole is one tagger, so two poles make two. The pole shows state 1 for a second on a tag.
- **Without a pole of its game in the room nobody is it**, and the field is only skated on. That
  is always so on the roller rink, whose furni data names two tagger effects (57 / 58) but which
  has no pole.
- When a tagger leaves, or a pole is put down among skaters, the skater longest in the game is it
  at once. Arcturus gives the place to the next skater to take a step; a furni here hears of a
  step only when it comes from other furni, so on a field of one piece nobody would be it.
- A pole picked up takes its tagger with it, unless another pole is free.
- A tag publishes a room event of its own, `TagHandedEvent`. It does **not** fire wired trigger 11
  (`wf_trg_collision`), which stays "a furni wired moved caught a user".
- Snowboarding is no tag game: its slope is an effect tile (effect 97).

### Phase 4: Freeze

On the game it shares with Banzai, as Habbo plays it (`qlab-ctx31` to `ctx42`; the summaries of
`RoomFreezeSystem` and of the field's furni name the recording behind each rule).

- **Start:** who stands on the field with a Freeze team plays, with the starting lives and one
  snowball. One with a Freeze team anywhere else is out of the team, one on the field in no team
  goes to an exit tile, and one in a wired or a Banzai team stays and does not play. The blocks
  are whole again, but for one an avatar stands on.
- **Lives need an exit tile** in the room as the game starts. A team then begins with 40 points
  for each of its players on the field, and a life is worth 10. Without an exit tile a hit
  freezes and shields, and nobody has lives, loses points or is ever out.
- **Throw:** a click on a tile, or the block on it, that the player stands on or beside. The
  snowball lies from the next beat and blasts two seconds after it.
- **Blast:** two tiles each way in four directions, one more for each range power-up, a tile every
  100 ms. It runs along the field only and stops at a whole block, which it breaks. A snowball
  it reaches blasts at once.
- **Hit:** a life and its 10 points lost, five seconds frozen, then five seconds shielded.
  Snowballs and range are kept. Out of lives, the player thaws, goes to an exit and leaves the
  team; who leaves the game takes 10 points for each life left and 10 for themselves.
- **Blocks:** breaking one and taking a power-up bring no points. Any avatar takes the power-up,
  and only a player gets it.

  | Power-up | What it does | Drawn, of 137 |
  |---|---|---|
  | none | | 55 |
  | range | a tile further, with no most | 29 |
  | snowball | one more at a time, with no most | 15 |
  | diagonal | the next snowball blasts diagonally, and only so | 3 |
  | mega | the next snowball blasts six tiles in all eight directions | 4 |
  | life | one more life and its points, for nothing at three | 11 |
  | shield | 9.5 s, counted from the last one taken | 20 |

- **Held:** a held game takes no throw, and nothing else waits for it: snowballs blast, players
  thaw and shields end as if it ran.
- **Effects:** team 40 to 43, shielded 49 to 52, frozen 12.
- **Lives** go to the room with `GamePlayerValueMessage` (the avatar's room index, the lives).
- **Not seen, with one player:** the thrower's team gains 10 points for an enemy, and the game
  ends when one Freeze team is left of several, unless someone still plays Banzai on the same
  game and has a tile left to lock. A game one Freeze team started alone runs until its counter
  ends it.

`RoomFreezeSystem` plays it; the furni are `freeze_tile` (`es_tile`), `freeze_block` (`es_box`)
and `freeze_exit` (`es_exit`). Every number is a `Freeze...` option on `RoomConfig`
(`Turbo:Rooms`), whose defaults are the numbers above.

### Achievements

All inferences from the badge texts and Arcturus Morningstar, with no official capture
(`docs/achievement-coverage.csv` has each row).

| Record | Counts |
|---|---|
| `FreezePlayer`, `FreezeWinner` | as Banzai's: seconds played, and the winners' points; a player out of lives still played |
| `EsA` | an enemy frozen, for the thrower (Arcturus gives it to the frozen player) |
| `FreezePowerUp` | a power-up taken |
| `FootballGoalScored`, `FootballGoalScoredInRoom` | a goal, for the kicker and for the room's owner |
| `TagB` | a tag taken on the ice (Arcturus never feeds it) |
| `TagC`, `RbTagC` | whole minutes of each stay on the ice or the rink |
| `TagA`, `RbTagA`, `RbBunnyTag` | the most field furni of the game a room of the owner's held when one was put down |

Not fed: `BattleBallQuestCompleted` and `FreezeQuestCompleted` (quests), and the Snow War,
snowboard and skateboard records, which belong to games that are not built.

### Phase 5: wired

No new boxes: the client has none the server lacks. Each rule gets a test for both games.

| Rule | Banzai | Freeze |
|---|---|---|
| A score in the game fires Score Achieved | locking a tile | freezing an enemy |
| It moves `@team.score` and the team conditions | yes | yes, the points a hit takes too |
| Game Starts and Game Ends follow the owning counter | yes | yes |
| A paused game scores nothing and fires nothing | stepping on a tile | throwing a snowball |
| A point from either game shows on both games' scoreboards | one test, both games in one room | |

The Banzai column is written in phase 0.
