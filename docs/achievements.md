# Achievements

- [Introduction](#introduction)
- [Install and configure](#install-and-configure)
- [Storage](#storage)
- [Definitions and extensions](#definitions-and-extensions)
- [States, retiring and seasons](#states-retiring-and-seasons)
- [Adding your own achievements without code](#adding-your-own-achievements-without-code)
    - [What an item holds](#what-an-item-holds)
    - [What an achievement waits for](#what-an-achievement-waits-for)
    - [Example: log in on 12 days of Christmas](#example-log-in-on-12-days-of-christmas)
    - [What a definition can count](#what-a-definition-can-count)
- [Habbo's achievements](#habbos-achievements)
- [For plugins](#for-plugins)
- [Achievement resolution furni](#achievement-resolution-furni)
- [Published coverage and hotel extensions](#published-coverage-and-hotel-extensions)
- [Administration and recovery](#administration-and-recovery)
- [Verification scope](#verification-scope)

## Introduction

Achievements process immediately after a validated catalog is imported. There is no activation date, baseline or historical-action backfill. Account age uses account creation time; online time credits only durably recorded intervals. Reloading definitions and restarting Turbo preserve progress and awards.

The official [Habbo achievements API](https://www.habbo.com/api/public/achievements) is the source of truth for published achievement names, categories, states and `requiredScore` thresholds. The snapshot retrieved on 2026-10-02 contains 167 records. The API does not define rewards, reducer semantics, source units, gameplay hooks, eligibility or attribution. The accompanying [coverage CSV](achievement-coverage.csv) records every snapshot row and the local mapping decision; it also lists three hotel extensions absent from the API. The official JavaScript client (`habbo-js`) is the reference for packet order and client behavior.

## Install and configure

Apply migrations `AddRespectAndPetOperationJournals` and `AddAchievements` through the normal EF migration workflow. They add tables and one column (`player_subscriptions.purchased_days_subscribed`); nothing else existing is altered. See [Storage](#storage) for what each table is for. Nothing is installed as the server starts: a new hotel takes [Habbo's achievements](#habbos-achievements) as it is set up, and any others come in a [content pack](packs.md), installed from the panel's Plugins page.

Configure `Turbo:Achievements:BadgeAssetDirectory` to the directory containing the hotel's badge PNGs, or `Turbo:Achievements:BadgeAssetUrl` to the URL the client loads badges from (`%badgename%` where the code goes), which is then checked instead. The hotel's configured external texts must contain each enabled badge's name, either its exact code or its numeric-level base, matching the client's localization lookup. A description is not required: Habbo itself serves some badges without one (bazaar17's ten levels), and the client shows a missing description as a blank line. Serve the same assets and texts to Nitro.

Nitro's `badge.asset.url` must resolve every enabled badge, including levels 11–20. A [sync](asset-bundles.md#syncing-from-habbo) takes Habbo's badges into `c_images/album1584` and a publish points the variable at the hotel's copy, with its custom badges beside them. Validation against `BadgeAssetDirectory` does not establish that the client's configured image endpoint serves those assets; `BadgeAssetUrl` checks that endpoint itself. A development URL query override can set `badge.asset.url` without changing the shared client configuration.

In the Turbo console:

```text
achievement retire twelve-days-of-christmas --apply retire-xmas-2026 Season is over
achievement unretire twelve-days-of-christmas --apply back-xmas-2027 Back for the season
achievement reload
```

The console moves an achievement to another [state](#states-retiring-and-seasons) and reloads the catalog. A change of state validates only, and says what it would do, unless `--apply <operation-id> <reason>` is given; applying publishes one audited revision. Failed reloads retain the working catalog. Operations are replayable: reusing an operation ID with different content is rejected. Definitions are not typed into the console: they are [installed from a pack](#adding-your-own-achievements-without-code) or edited on the panel's Content page. The in-game `:refresh achievements` operator command does the same as `achievement reload`. To keep a copy of the hotel's catalog, [make a pack of it](packs.md#making-a-pack-from-a-hotel).

Configuration defaults:

| Setting | Default | Meaning |
| --- | --- | --- |
| `Turbo:Achievements:RecoverySeconds` | 5 | Persistent dispatcher poll interval |
| `Turbo:Achievements:RecoveryBatchSize` | 100 | Players/operations per recovery batch |
| `Turbo:Achievements:FactBatchSize` | 100 | Facts consumed in one player turn |
| `Turbo:Achievements:ArchiveShowsAll` | false | List every archived achievement to every player; by default only to players who progressed it |
| `Turbo:Achievements:FactRetentionDays` | 30 | Days a processed fact is kept for idempotent admission before it is deleted; `0` keeps them |
| `Turbo:Achievements:MaxDefinitions` | 1000 | Catalog size limit |
| `Turbo:Achievements:MaxDistinctValues` | 100000 | Distinct reducer storage limit |
| `Turbo:Achievements:MaxMatchValues` | 1000 | Most values a definition's match list may hold |
| `Turbo:Achievements:ResolutionDays` | 30 | Days a player has for a resolution on a furni whose definition sets no end date ([Achievement resolution furni](#achievement-resolution-furni)) |
| `Turbo:Achievements:DefaultCategory` | identity | List packet's default category |
| `Turbo:Achievements:ShowCongratulationsDialog` | true | Level-up dialog flag; corner notifications remain enabled |
| `Turbo:Achievements:DucketRewardsToVault` | true | A level's ducket reward waits in the earnings vault's Achievements category until claimed, as on Habbo; false credits the purse. Other currencies always go to the purse |
| `Turbo:Players:AchievementOnlineIntervalSeconds` | 30 | Durable online checkpoints; also flushed on clean disconnect |

## Storage

Seven achievement tables, plus four operation journals that belong to respect and pet care:

| Table | Holds | Why it is a table |
| --- | --- | --- |
| `achievement_definitions` | Every published revision of every definition | Revisions are immutable; facts and open awards freeze one |
| `achievement_audit` | Operator imports and actions, with operation IDs | Idempotent, replayable administration |
| `achievement_facts` | Authoritative facts waiting to be processed | Crash-safe outbox; pruned after `FactRetentionDays` |
| `achievement_progress` | One row per player and achievement | Reducer state, `EarnedLevel`/`CompletedLevel` cursors, `ScoreEarned` and the short list of open awards |
| `achievement_distinct_values` | Values a player has contributed to a distinct counter | Unbounded, so a fact costs one key lookup |
| `achievement_projections` | One row per player: score, earned levels, publication flag, catalog stamp, last observed state | Hot-path totals and the leaderboard |
| `achievement_wallet_receipts` | One receipt per currency reward | Exactly-once credit, committed with the balance |

`player_resolutions` holds what a player picked on an [achievement resolution furni](#achievement-resolution-furni), one row per furni; no achievement reads it.

Levels deliver strictly in order, so there is no row per level. A level that is earned but not finished is an *open award* on the achievement's progress row. It freezes the definition revision it was earned under and tracks how many rewards are delivered; once the rewards, badge and score are durable it is marked completed, and it is forgotten when the player has been shown it. History per level is deliberately not kept: `CompletedLevel`, `ScoreEarned` and `LastLevelAtUtc` answer what a player has and when they last advanced, and operator actions stay in the audit.

Membership state needs no table of its own. Every grant covers exactly its days with no overlap and nothing shortens a membership, so time spent as a member is `total_days_subscribed` minus what is left of the current run, and purchased days are `purchased_days_subscribed`. The badge a player holds for an achievement is found from the badge family (the code without its level suffix), so no entitlement table is kept.

`human_respect_operations`, `human_respect_participant_receipts`, `pet_respect_operations` and `pet_nutrition_operations` make respect and pet care durable on their own: they guard quota and double credit and let recovery resume a half-finished action. They are created by their own migration, `AddRespectAndPetOperationJournals`. Achievements only attach a fact to the same transaction.

## Definitions and extensions

An achievement is known by its key. Its ID is the hotel's own: the first time a key is published it takes the next free number from 50,000 up, above every number of Habbo's, so two hotels number the same achievement differently, and a pack never names one. The ones a new hotel [starts with](#habbos-achievements) come with numbers of their own, below those. IDs and keys are permanent. Revision numbers increase; published revisions are immutable. Existing source identity, reducer and level count cannot be reinterpreted or shortened, with one exception: a definition on the placeholder source `catalog.unhooked` (which nothing records) may be moved once to a real source and reducer, because no progress can exist yet. For API-mapped families, the requirements, categories and states of Habbo's achievements follow the snapshot described below; do not substitute provisional hotel thresholds. Each level declares its cumulative requirement, explicit badge code, score and typed rewards. Badge codes begin with `ACH_` and use a stable base followed by the level number, as required by the standard badge-limit packet. Rewards are hotel policy because the API does not publish them: Habbo's achievements give 10 score per level here, and duckets on the 87 levels a reward was captured for on 2026-10-17.

Supported reducers are counters, distinct values, maximum values, UTC calendar streaks, elapsed interval unions and rank attainment. Source facts retain their stored units; `UnitDivisor` converts accumulated values for display and threshold comparison. A divisor may change only in a new definition revision. That changes conversion, not stored source facts, and completed awards retain their frozen definition revision. Rank requirements descend and use display method 1 to hide numeric progress. Criteria do not execute arbitrary scripts or SQL.

Plugins register complete typed batches through `IAchievementCatalog.RegisterSources` and `IAchievementRewardRegistry.Register`. Registrations are disposable; collisions reject the entire batch. Sources normalize authoritative successful gameplay into versioned `AchievementFact` records using `IAchievementFactRecorder`. Record facts in the originating database unit of work, or durably before acknowledging accepted transient actions. Stable operation IDs identify one action, not a packet or a mutable before-value. Facts include UTC timestamps and applicable session/interval identities. An admitted fact freezes its definition bindings and remains processable after its producer unloads. A binding is the definition's id and revision: revisions are immutable and stay in `achievement_definitions`, so a fact whose revision the catalog has since replaced is still evaluated against exactly that revision. A fact whose revision is not stored stays unprocessed and is reported until it is restored.

Plugins react to completed levels by registering `IAchievementObserver` through `IAchievementObserverRegistry.Register`. After an award commits (rewards, badge and score all durable), each observer receives an `AchievementLevelCompleted` describing the frozen award. Notification is best effort: it runs off the player's achievement grain, a crash between the commit and the call loses it, a throwing observer is logged without affecting delivery or other observers, and events for one player may arrive out of order (use `Level` and `EarnedAtUtc`). Blocked awards notify nothing until they complete. Use an observer for notifications and soft side effects; anything that must happen exactly once belongs in a reward handler.

Reward handlers implement `IAchievementRewardHandler`. A handler receives a player, immutable award key and versioned payload. It must commit a durable idempotency receipt with its effect, reject payload collisions, and safely replay after a crash. Returning successfully means delivery is durable. Handler unloading blocks pending awards until a compatible handler returns.

## States, retiring and seasons

Every definition has a `State`:

| State | Accrues progress | Who is shown it |
| --- | --- | --- |
| `Disabled` | no | nobody (hidden) |
| `Enabled` | yes, inside its window | everyone |
| `Archived` | no | players who progressed it, in the client's Archive tab (everyone with `ArchiveShowsAll`) |
| `OffSeason` | no | everyone; the client shows it like a normal one |

`WiredControlled` exists in the client but is not supported and is refused. Nothing that was earned is ever taken back: levels, badges and score stay, and archived achievements still count toward the totals. An award already opened, and a fact already recorded, still finish after the state changes.

To stop awarding something, `achievement retire <key>`. It publishes a new revision that is archived, so there is no hand-edited revision number and the change is on record; `unretire` turns it back on (it needs its badge images and texts again, like any enabled achievement), `disable` hides it from everyone and `offseason` marks it off-season. A hotel owner who wants a Habbo achievement gone from the list retires or disables it; there is no delete, because an ID and key are permanent.

An enabled definition can be **seasonal**: `ActiveFromUtc` (inclusive) and `ActiveUntilUtc` (exclusive). Before the window it is hidden, inside it it accrues, and after it it is archived. A fact belongs to the window by when it occurred, and the achievement it counts toward is frozen with the fact. Time-based progress (online time, streaks) does not accrue while an achievement is not accruing, so turning one back on starts counting from then.

## Adding your own achievements without code

A hotel owner defines an achievement in data over the facts the hotel already records, and installs it as a [content pack](packs.md): a folder with a `manifest.json` and a `content/achievements.json`, uploaded as a zip or linked from GitHub on the panel's Plugins page. The plan shown before the install says what becomes of each achievement, and nothing is published until you confirm.

```json
// content/achievements.json
[
  {
    "key": "twelve-days-of-christmas",
    "category": "christmas",
    "source": "identity.login",
    "reducer": "Distinct",
    "match": { "valueFrom": "UtcDate" },
    "levels": [
      { "requirement": 3, "badgeCode": "ACH_TwelveDaysOfChristmas1" },
      { "requirement": 6, "badgeCode": "ACH_TwelveDaysOfChristmas2",
        "rewards": [{ "currency": "activity_points:0", "amount": 50 }] }
    ]
  }
]
```

An item names no ID and no revision, and one that does is reported as unreadable, as any item with a field the section does not know. What becomes of it follows the rules every content section has ([What becomes of each item](packs.md#what-becomes-of-each-item)):

- A key the hotel does not have is published with the hotel's next free ID, as revision 1.
- An achievement the pack gave before and now changes is published as its next revision. Never number one yourself.
- One equal to what the hotel has is left alone. One staff changed since the pack gave it, or that the hotel had of its own, is kept as it is unless the install is told to overwrite.
- One a newer version of the pack no longer has stays. To stop awarding it, [retire it](#states-retiring-and-seasons).

Each install publishes what it writes as one atomic, audited batch (`achievement_audit`, with the actor `plugin:<key>`), through the same check a publish from the panel goes through. An achievement the catalog refuses is listed with the catalog's reason (a badge code another achievement has, fewer levels than the achievement had, an active window that ends before it starts) and the others are still installed.

Uninstalling the plugin with its data never deletes an achievement, because what players earned is never taken back: each one still as the plugin gave it is published once more as `Archived`. One that is already archived or disabled stays as it is.

### What an item holds

| Field | When left out | Meaning |
| --- | --- | --- |
| `key` | required | What the achievement is known by, for good: lower case letters, digits, `.`, `_` and `-`, starting with a letter |
| `category` | required | The tab it is listed under; a new one needs only its name text (`quests.<category>.name`) |
| `subCategory` | none | The client's sub category |
| `order` | 0 | Its place in the category |
| `displayMethod` | 0 | How the client shows progress: 0, 1 or 2 |
| `source`, `sourceVersion` | required, 1 | The kind of fact it counts ([What a definition can count](#what-a-definition-can-count)) |
| `reducer` | required | How it counts: `Counter`, `Distinct`, `Maximum`, `CalendarStreak`, `ElapsedSeconds` or `Rank` |
| `unitDivisor` | 1 | What the counted value is divided by for display and for the levels (60 turns seconds into minutes) |
| `state` | `Enabled` | `Enabled`, `Disabled`, `Archived` or `OffSeason` |
| `activeFromUtc`, `activeUntilUtc` | always | A [season](#states-retiring-and-seasons), as UTC times (`2026-12-25T00:00:00Z`) |
| `match` | everything | `values`: the only fact values counted; `valueFrom`: `Fact` or `UtcDate` |
| `levels` | required | Each level's `requirement` (cumulative), `badgeCode`, `score` (10) and `rewards` (none) |

A reward is `{ "currency": "activity_points:0", "amount": 50 }`. The currency is named by what it is, never by a hotel's name or row for it: `credits`, `silver`, `emeralds`, or `activity_points:` and the number the client knows the points by (0 is duckets, 5 diamonds). A reward another plugin's handler pays names it instead: `{ "handler": "myplugin.trophy", "version": 1, "payload": "{...}" }`.

### What an achievement waits for

An achievement **waits** while it names something the hotel lacks, and the plan and the plugin's Content tab list what:

| Listed as | Give the hotel |
| --- | --- |
| `currency activity_points:0` | That currency, on the Content page or from a pack (a new hotel [starts with](database.md) duckets) |
| `source myplugin.heist-completed (version 1)` | The plugin that registers the source, loaded |
| `badge image ACH_ChristmasRooms1.png`, or its URL when `BadgeAssetUrl` is set | The image, where the hotel's badges are; only an enabled achievement needs it |
| `text badge_name_ACH_ChristmasRooms` | The badge's name text; only an enabled achievement needs it. A description is not waited for: one the hotel lacks shows blank |

Then choose **Install its content again** on the plugin's Content tab. Nothing is checked on its own: an achievement stays waiting until the content is installed again.

A pack brings its texts itself, in `gamedata/external_texts.txt` ([Themes & Patches Without Code](plugin-data.md)):

```text
quests.christmas.name=Christmas
badge_name_ACH_TwelveDaysOfChristmas=Twelve Days of Christmas
badge_desc_ACH_TwelveDaysOfChristmas=Log in on %limit% of the 12 days of Christmas.
```

One badge name and description under the badge's base covers every level; a text for an exact level code overrides it. A new category needs nothing but its name text: the client builds its categories from whatever the server sends, and has no category icon. A plugin's texts are given to the hotel as the plugin is put in place, which is after the plan is drawn and before its content is installed. So the plan of a first install lists the pack's own texts as missing, and the install that follows finds them. The same holds for a currency the same pack brings.

Badge images are not part of a pack. Put `<badge code>.png` for every level in `Turbo:Achievements:BadgeAssetDirectory` (or on the host `BadgeAssetUrl` names), and serve the same files to Nitro.

### Example: log in on 12 days of Christmas

[`examples/achievements`](examples/achievements/content/achievements.json) is a complete pack: a manifest, two achievements and [their texts](examples/achievements/gamedata/external_texts.txt). `twelve-days-of-christmas` listens to logins, counts the distinct UTC days (`"match": { "valueFrom": "UtcDate" }`, so two logins on one day count once), awards at 3, 6, 9 and 12 days, and is only live from 25 December to 6 January. `visit-the-christmas-rooms` counts how many of three named rooms a player has entered (`"match": { "values": ["1001", "1002", "1003"] }`).

Zip the folder's contents and install the zip on the Plugins page; add the six badge images first, or the two achievements wait for them. The test suite installs the pack exactly as written, so it stays correct.

### What a definition can count

A definition picks a source (the kind of fact) and a reducer (how to count it). A source allows its usual reducer and the others listed:

| Source | Records | Reducers |
| --- | --- | --- |
| `identity.login` | each login | `CalendarStreak`, `Counter` (total logins), `Distinct` (with `UtcDate`: distinct days) |
| `explore.admitted-room` | entering another player's room; value is the room id | `Distinct`, `Counter` |
| `presence.online` | online intervals | `ElapsedSeconds` |
| `identity.account-age`, `membership.eligible-seconds`, `membership.purchased-days`, `pets.owned`, `builder.floor-heights` | a state value | `Maximum` |
| `identity.figure-change`, `identity.motto-change`, `explore.furniture-use`, `social.respect-given`, `social.respect-received`, `pets.nutrition-supplied`, `pets.level-increase`, `pets.respect-given`, `pets.respect-received` | each action | `Counter` |
| `builder.room-rank` | a room's ranking | `Rank` |
| `crackables.hit`, `crackables.cracked`, `crafting.crafted`, `games.battleball-tile-locked`, `games.room-game-points`, `games.room-game-action` | each hit, crack, craft or game result; value is the achievement name it counts towards, lower case | `Counter` |
| `games.room-game-furni` | a tag game field's tiles in the owner's room; value as above | `Maximum` |
| `catalog.unhooked` | nothing | any, but never enabled |

`match` narrows what is counted without running anything: `values` lists the exact fact values to listen to (such as room ids), and `valueFrom` chooses what a distinct achievement counts, the fact's own value or the UTC date it happened on. Furniture use carries no item information yet, so a furniture-specific achievement needs a plugin that records its own fact. Criteria never run scripts or SQL.

## Habbo's achievements

`scripts/sql/fresh-start/achievements.sql` is Habbo's catalog. [`setup`](installation.md#3-set-up-the-hotel) offers it to a new hotel, and it can be run by hand ([Database](database.md#a-new-hotels-rows)). It fills only a hotel with no achievements at all, so it changes nothing on one that has some. What it gives is the hotel's from then on: edit, retire or re-goalpost any of it.

It has every published record the pinned snapshot can express, 168 achievements with their real categories and thresholds, under the numbers the server always gave them (1001 to 1018, and 10003 to 10334):

- 55 are enabled, on sources the server records, and count from the start. Their names and badge images are Habbo's own: the names come with Habbo's external texts ([Gamedata](gamedata.md)), the images from the badge host. Until the hotel has them there is no name or image to show, and a change to one that leaves it enabled is refused, naming what is missing. Turning it off or retiring it needs neither.
- Nothing in the hotel records the facts the other 113 need yet, so those are `Disabled` (retired ones `Archived`), all but one on the placeholder source `catalog.unhooked`. Point one at a source something records (a plugin, or a later release) before enabling it; Turbo refuses to enable one nothing feeds.

66 of the achievements pay duckets (`activity_points:0`) on some level. On a hotel without that currency such a level stays pending, with what blocks it ([Administration and recovery](#administration-and-recovery)), until the hotel has it.

`DailyHotelPresence` (no levels in the API) and `RecycledItems` (thresholds that do not rise) cannot be carried faithfully and are listed in the [coverage CSV](achievement-coverage.csv). Badge codes of names that end in a digit take an underscore before the level (`ACH_bazaar17_1`), because the client reads trailing digits as the level.

A hotel that ran a server from before 2026-12-20 has them already, under the same numbers: that server installed them as it started. Some may be in an older form there, since the level rewards and what the crafting achievements count were added later. To bring such a hotel up to date, run the file on a new hotel, [make a pack](packs.md#making-a-pack-from-a-hotel) of its achievements and install that. The install publishes the ones the hotel lacks, leaves each equal one alone and keeps each one that differs as the hotel's own, saying which; install with **overwrite** to publish the pack's form of those as their next revision.


## For plugins

A plugin adds achievements in three ways, and none needs a database context:

- **Record a fact** when something finishes that a definition can count. `IAchievementFacts.RecordAsync` stores it, does nothing if that operation was already recorded or nothing listens, and asks for the player's progress to be updated without making the caller wait, so it is safe to call from a grain.

```csharp
await facts.RecordAsync(
    playerId,
    new AchievementFact
    {
        OperationId = $"heist:{heistId}:{playerId}", // one id per action: recording it again does nothing
        Source = "myplugin.heist-completed",          // a source the plugin registered
        OccurredAtUtc = DateTime.UtcNow,
    },
    ct);
```

- **Register a source** the plugin records, with `IAchievementCatalog.RegisterSources`, and tell hotel owners what definitions can use it. Code that changes the database itself should record the fact in the same unit of work with `IAchievementFactRecorder` instead, so it commits or rolls back with the change.
- **Ship definitions** in the plugin's `content/achievements.json` ([Adding your own achievements without code](#adding-your-own-achievements-without-code)). They are installed with the plugin, and one on a source the plugin registers is given once the plugin is loaded.

Reward handlers and observers are described above.

### Hearing every fact

A plugin that counts what players do itself (quests, streaks, a season pass) declares an `IAchievementFactListener`, as core's quests and reward tracks do. There is nothing to register: the class is found as the plugin loads, built with the plugin's services, and removed as it unloads. It must be public, concrete and top level. It hears every valid fact any part of the hotel records, whether or not an achievement counts it; `AchievementSources` lists core's.

```csharp
public sealed class QuestListener(IGrainFactory grains, ILogger<QuestListener> logger) : IAchievementFactListener
{
    public void OnFactRecorded(PlayerId playerId, AchievementFact fact)
    {
        if (fact.Source != AchievementSources.BADGE_WORN)
            return;

        // The plugin's own grain (docs/grains.md). Not awaited: whoever recorded the fact is waiting.
        grains.GetGrain<IQuestGrain>(playerId.Value)
            .CountAsync(fact.OperationId, fact.Value, CancellationToken.None)
            .LogAndForget(logger, "count a badge of player {PlayerId}", playerId);
    }
}
```

- It runs in the turn of whoever recorded the fact (a room, a wallet, an inventory). Hand the fact on and return: no waiting, no database.
- It hears the fact before the caller saves, so a save that fails has still been heard. Use the fact's `OperationId` to count an action once.
- One that throws is logged at error level and skipped: the fact is recorded and the other listeners hear it.

## Achievement resolution furni

The New Year's Resolution and Lunar Challenge statues (`ny2013_res`, `ny2013_extrares`, `ach_resolution_test`, `china_c24_resolution1`, `china_c24_resolution2`) have the logic `achievement_resolution`. Their owner picks an achievement on one and has until a date to reach its next level. In time, the furni becomes a trophy with that level's badge, the player's name and the date; too late, it withers. Until then they may drop the resolution and pick again. Nobody but the owner can use it, and wired cannot change its state.

The hotel chooses what a furni offers in its definition's extra data:

```json
{ "achievement_resolution": { "achievements": ["RoomEntry", "Login"], "endsAt": "2027-01-31T00:00:00Z" } }
```

- `achievements` are definition keys, shown in that order; a key that is not in the catalogue, or whose achievement is not enabled now, is left out. Without it the first 20 of the catalogue are offered, which is what the client's window has room for: its grid does not scroll. Name no more than 20.
- `endsAt` ends every resolution made on the furni, as Habbo's campaigns did; a furni nobody started by then withers when it is opened. Without it a player has `Turbo:Achievements:ResolutionDays` from the moment they pick.
- A `Rank` achievement is never offered: a place in a ranking is no progress towards a level. One whose levels are all done, or that another of the player's furni runs already, is shown greyed out with the reason.

The resolution belongs to the player (`PlayerResolutionGrain`, `player_resolutions`), so it goes on while the furni is in an inventory or an empty room. It is reached when the achievement grain completes the level; the furni is told at once when its room is loaded, and otherwise asks when it is placed or its room loads, as it does when the time is up. Whether a level was reached is read from `achievement_progress`, so nothing is lost if a message is. A furni given away unfinished starts over with its next owner; a trophy stays the first owner's.

## Published coverage and hotel extensions

The hand-mapped achievements are shown below by key, 15 of them standing for an API record. Exact published thresholds are retained in `achievement-coverage.csv`; its `Published_RequiredScore` column preserves each API sequence. API state and category are listed as returned on 2026-10-02. An `ENABLED` API state does not prove that a corresponding gameplay hook exists in this server.

| Key | API ID / name | API category / state | Levels | Mapping |
| --- | --- | --- | ---: | --- |
| `online` | 19 / AllTimeHotelPresence | identity / ENABLED | 20 | Durable online intervals; display conversion follows the published values |
| `login` | 4 / Login | identity / ENABLED | 20 | Local login source; API metadata alone does not define streak eligibility |
| `account-age` | 11 / RegistrationDuration | identity / ENABLED | 20 | Account creation duration |
| `figure` | 6 / AvatarLooks | identity / ENABLED | 1 | Successfully persisted figure changes |
| `motto` | — | hotel extension | 1 | Successfully persisted motto changes; absent from API |
| `hc-duration` | 163 / VipHC | identity / ENABLED | 5 | Published thresholds `0,12,24,36,48` months; use the 31-day month convention; eligibility gates the zero-threshold first level |
| `purchased-hc` | 289 / HC | identity / ENABLED | 5 | Published sequence is `14,360,720,1080,1440`; API does not define the server fact hook or unit |
| `rooms-visited` | 8 / RoomEntry | explore / ENABLED | 20 | Distinct successfully admitted other-owner rooms |
| `furniture-use` | 291 / HabboExplorer | explore / ENABLED | 1 | Successful permitted furniture use |
| `respect-given` | 18 / RespectGiven | social / ENABLED | 20 | Completed durable human-respect operation |
| `respect-received` | 17 / RespectEarned | social / ENABLED | 10 | Same completed operation, attributed to recipient |
| `pets-owned` | 23 / PetLover | pets / ENABLED | 10 | Current owned pets across inventory and rooms |
| `pet-nutrition` | 25 / PetFeeding | pets / ENABLED | 20 | Actual capped nutrition supplied |
| `pet-levels` | 24 / PetLevelUp | pets / ENABLED | 10 | Successfully persisted pet level increases |
| `pet-respect-given` | 26 / PetRespectGiver | pets / ENABLED | 20 | Completed durable pet-respect operation |
| `pet-respect-received` | 27 / PetRespectReceiver | pets / ENABLED | 10 | Same completed operation, attributed to pet owner |
| `floor-heights` | — | hotel extension | — | Distinct walkable heights; disabled while required hotel badge assets are unavailable |
| `room-rank` | — | enabled hotel extension | 9 | Positive-vote eligible room ranking; no equivalent API record |

The API record `BasicClub` (#32, `identity`, `ARCHIVED`) is retired and is not the source for `hc-duration`. `VipHC` (#163) is the enabled record used there. `DailyHotelPresence` (#14) is enabled but has no `levelRequirements` in the snapshot, so it is not mapped as a leveled family. The similarly named `HabboBuilder_TSale_` and archived design records are not the floor-height criterion of `floor-heights`.

The remaining API records are listed in the coverage CSV with their exact state and thresholds. Unmapped rows identify that a verified authoritative hook is missing or has not been established here; the table does not claim a complete audit of every possible server path. Game achievements need a mode-specific completed result and eligible-player attribution, which generic room or Wired activity cannot establish. Gift achievements require successful purchase and delivery facts, including the receiver; opening a present alone is insufficient. Do not infer historical action totals from present state.

## Administration and recovery

The `command.achievements` permission gates `achievements`. The normal command registry generates its help. Arguments are player selector, action (`inspect`, `advance`, `reconcile`, `retry`), achievement ID, absolute progress, operation ID and remaining text as audit reason. Supply zero ID/progress placeholders for actions that do not use them. `advance` only moves progress forward; rank changes require authoritative rank facts. Reconcile evaluates recorded progress and current authoritative state. It cannot invent past actions, alter frozen rewards or revoke levels. Retry resumes durable pending rewards. Audits retain actor, reason, operation ID, request and before/after state.

Progress, crossed awards and fact consumption commit atomically. An earned level freezes the definition revision it was earned under, which stays readable in `achievement_definitions`, so a later catalog cannot change what was promised. Levels deliver in order within an achievement; blocked awards do not stop unrelated achievements. Unknown handlers/currencies, invalid payloads and overflow are visible through pending-award inspection and server logs. Repair the handler or mapping and retry; never edit an open award to pretend delivery succeeded.

Wallet balances and award receipts commit together. A player holds one badge per achievement, the level they are at: reaching a level removes every lower level of that achievement from the inventory, manual or earned, and a worn lower level hands its slot to the new one. A higher level the player already owns is kept instead. Accounts that still own every earlier level are collapsed to their highest the next time the achievement list is requested. Badge directory refreshes are replayable. Owned levels are recognised by their badge prefix, which a validated catalog keeps stable and unique per achievement, so a new revision must not rename the prefix of an achievement players already hold: the old badge would be left behind. Human and pet respect use durable participant receipts and completion journals. Recovery rotates through pending operations and players, including offline players. The achievement list request is read-only. Login reconciles a player: state values (account age, owned pets, membership, floor heights, room rank) are recorded as facts only when they moved, and the badge cleanup and the re-evaluation of retained progress run only when the catalog revisions differ from the player's stored stamp (an operator's `reconcile` forces both and recomputes the totals). The score and earned-level totals are kept incrementally as awards complete and recomputed from each achievement's completed levels and frozen scores whenever a player is evaluated against a changed catalog. Level-up presentation is not polled: an offline player is shown their completed awards when the achievement list is requested on their next session. Completed rewards and score projections recover independently of a connected client.

Pet return and room flush serialize their read/write units, preserve monotonic level, experience and respect, and record level gains in the same transaction even when pickup happens before the next flush. Returns retry deadlocks and lock timeouts in fresh transactions up to three attempts. Pickup and room deletion keep avatars until the inventory write succeeds. Composting waits for admitted pet respect to complete so its recipient cannot disappear after quota has been spent.

Achievement score is the sum of completed frozen score rewards. Achievement level is the sum of each achievement's highest completed level, including archived achievements. Login, profile and room consumers receive the appropriate projection. Leaderboard type 2 ranks earned levels, independently of score and manually owned badges.

Nitro requests the list once per session; unsolicited data does not open the window. It uses cumulative level offsets and final-level handling, category filtering/order, unseen IDs, account resets and queued two-second level transitions. Inventory and notifications coordinate badge updates. Client presentation deduplication is session-local; server receipts protect durable rewards across sessions and restarts.

## Verification scope

Shared packet fixtures cover lists, updates, score, level-up fields, cumulative offsets and final levels. Backend tests exercise reducers, authoritative state, failed profile writes, respect coordination, nutrition caps, reward retries, frozen revisions, separate score/level totals, badge ownership and wallet replay. Client checks cover state, categories, links, exclusions, transition timing, notification flags and account changes. Live verification uses Turbo-issued tickets and a dedicated development account. Database migrations and imports should always be dry-run reviewed before applying to another hotel.
