# What the client gates, and on what

- [Introduction](#introduction)
- [The two findings that matter](#the-two-findings-that-matter)
- [Security levels: the complete table](#security-levels-the-complete-table)
    - [Level 2 — Partner](#level-2--partner)
    - [Level 4 — Employee](#level-4--employee)
    - [Level 5 — Moderator](#level-5--moderator)
    - [Level 7 — Community](#level-7--community)
    - [What isAmbassador gates](#what-isambassador-gates)
- [Room controller level: the complete table](#room-controller-level-the-complete-table)
- [What this tells us about the design](#what-this-tells-us-about-the-design)
- [Caveats](#caveats)

## Introduction

Every place the Flash client asks about a player's security level or their control over a room,
read from `D:\Habbo\WIN63-202609091217-117204808\scripts-deob` on 2026-09-20. This is the
expectation the server has to satisfy; `docs/permissions.md` is the plan that fits it.

Read this before designing anything, because two of the findings change the design.

## The two findings that matter

**1. `isAnyRoomController` is not a separate flag. It is `securityLevel >= 5`.**

```actionscript
public function get isAnyRoomController() : Boolean { return §_-f1t§ >= 5; }
public function hasSecurity(param1:int) : Boolean  { return §_-f1t§ >= param1; }
```

Both read the same field, set once from `UserRights.securityLevel`. So "controls every room in the
hotel" is not something the client can be told separately — it *is* security level 5, and it
appears in seventeen places as `isAnyRoomController`, usually beside `roomControllerLevel >= 1`.
A server that wants a staff member to control every room has to send them `securityLevel >= 5`;
there is no other channel. That is why `docs/permissions.md` §7 has one node for it,
`room.control.any`, which the projection must get right, rather than two independent permissions.

**2. `UserRights` is re-readable, and `topSecurityLevel` is a high-water mark.**

```actionscript
§_-f1t§ = _loc2_.securityLevel;                       // replaced
§_-db§  = Math.max(§_-db§, _loc2_.securityLevel);     // never lowered
```

So sending `UserRights` again lowers `hasSecurity` live — a rank change does not need a
reconnect. But `topSecurityLevel` only ever rises, and the client sends it back to the server in
`RenderRoomMessageComposer` and `RenderRoomThumbnailMessageComposer` (mixed into a `status`
field). It is an anti-tamper breadcrumb for the camera, not a permission. Do not treat a
`topSecurityLevel` the client reports as authority for anything.

## Security levels: the complete table

`hasSecurity(n)` is `securityLevel >= n`, so a level inherits everything below it. Levels the
client actually asks for are **2, 4, 5 and 7** — and they line up with `SecurityLevelType` as it
already stands (`Partner = 2`, `Employee = 4`, `Moderator = 5`, `Community = 7`).

### Level 2 — `Partner`

| Gated | Where | Passing it |
| --- | --- | --- |
| `:furni` chat command (the furni chooser) | `ChatInputWidgetHandler:322` | `roomControllerLevel >= 1` **or** security 2 **or** `isAmbassador` |

### Level 4 — `Employee`

| Gated | Where | Passing it |
| --- | --- | --- |
| `:kick` and `:mute` go to the **server** instead of being handled locally | `ChatInputWidgetHandler:247,262` | Without security 4 the client kicks/mutes by itself and needs `roomControllerLevel >= 1`. With it, the command text falls through to the server's own parser. |
| `:uc` — classify room or hotel users | `:404` | security 4 only. The server answers on `room.moderate.any`, the node that gives 4 |
| `:anew`, `:avisit`, `:aalert` — ambassador tools | `:417,423,436` | `isAmbassador` **or** security 4 |
| `:csmm` — force a checksum mismatch | `:237` | security 4 only |
| Saving a floor plan, and its import/export dialog | `BCFloorPlanEditor:189,248`, `ImportExportDialog:36` | Builders Club seconds left **or** security 4 |
| The wired menu | `WiredMenuController:289` | security 4 |
| Wired variable-fx campaign icons | `VariableFxVisualizationSettingsPreset:91` | a config flag **or** security 4 |
| Guild forum selector in the catalog | `GuildForumSelectorCatalogWidget:20` | security 4 |
| Staff options in room create | `RoomCreateViewCtrl:353` | security 4 |
| The "door mode overridden" notice is **hidden** for staff | `RoomSettingsCtrl:726` | shown when `hiddenByBc && !hasSecurity(4)` |
| ~~Picking up somebody else's furni from the info stand~~ | `handler/§_-J2H§:132` | **Wrong for the 20260909 build**: it has no such call. `InfoStandFurniView.updatePickupMode` gives full pickup to the furni's owner or `isAnyRoomController` (5), and eject to the room owner or `roomControllerLevel >= 3` |
| An info stand detail | `InfoStandFurniView:467` | security 4 |
| Chat input styles | `RoomChatInputView:371` | security 4 |
| Snow war / game manager debug | `SnowWarUI:94`, `HabboGameManager:149` | security 4 |
| Reward track | `RewardTrackController:164` | security 4 **or** 5 |

### Level 5 — `Moderator`

| Gated | Where | Passing it |
| --- | --- | --- |
| **Control of every room** (`isAnyRoomController`) | seventeen sites; see the next section | security 5 |
| The moderation tool | `ModerationManager:191` | security 5 |
| Opening the Builders Club catalog without a membership | `HabboCatalog:1635` | `builders.club.enabled` **or** security 5 |
| A purchase confirmation path | `PurchaseConfirmationDialog:835` | security 5 |
| `:reload` and `:rollback` | `ChatInputWidgetHandler:344,350` | `roomControllerLevel >= 4` **or** security 5 |
| Deleting any guild | `GroupDetailsCtrl:127` | owns it **or** security 5 |
| Editing room settings (settings, floor plan editor and thumbnail buttons) in any room | `NavigatorData.canEditRoomSettings` | room owner **or** security 5. An older reading called this "entering any room"; nothing in the client gates entry |
| Cancelling anyone's rentable space | `RentableSpaceDisplayWidget:141` | owns the furni **or** security 5 |
| An info stand action | `InfoStandWidgetHandler:1553`, `handler/§_-E1f§:77` | security 5 |
| An info stand furni detail | `InfoStandFurniView:119` | shown when **not** security 5 |

### Level 7 — `Community`

| Gated | Where | Passing it |
| --- | --- | --- |
| Staff-only navigator flat categories, in room create and in enforce-category | `RoomCreateViewCtrl:188`, `EnforceCategoryCtrl:52` | a category that is not `staffOnly`, **or** security 7 |

The server checks the same flag: `NavigatorCategoryAccess.CanSee` lets a player see a `staffOnly`
category only with `navigator.category.staff`, which projects to 7, and compares `MinRank` with
the derived level (`docs/permissions.md` §16).

### What `isAmbassador` gates

Separate boolean in `UserRights`, not a level. It substitutes for security 4 on `:anew`,
`:avisit` and `:aalert`, and adds the ambassador mute options to the info stand
(`InfoStandWidgetHandler` — `RWUAM_AMBASSADOR_MUTE_*`). Nothing else.

## Room controller level: the complete table

`RoomSession.roomControllerLevel` accepts **0 to 5** and logs an "Invalid roomControllerLevel"
warning and falls back to 0 for anything else — so the server must stay inside that range. The
server's `RoomControllerType` already matches: `None 0, Rights 1, GroupRights 2, GroupAdmin 3,
Owner 4, Moderator 5`.

It is also **suppressed entirely in play-test mode**: the getter returns 0 when `_playTestMode`
is set, so a wired play-test session has no room rights by design.

| Level | Gated | Where |
| --- | --- | --- |
| `>= 1` | The floor plan editor button; furni move/rotate/pickup buttons; the dimmer, background-colour, area-hide, clothing-change, mannequin, playlist and jukebox widgets; the user chooser when the room disables it; `:kick` / `:mute` handled locally; the pet menu; hover cursors over furni; `:chooser` | `RoomInfoViewCtrl:268`, `RoomDesktop:1348,2159`, `FurnitureDimmerWidgetHandler:103`, `FurnitureBackgroundColorWidgetHandler:105`, `FurnitureAreaHideWidgetHandler:122`, `FurnitureClothingChangeWidgetHandler:83`, `MannequinWidget:129`, `PlayListEditorWidgetHandler:135`, `PetMenuView:102`, `RoomEngine:814`, `InfoStandFurniView:635,644`, `ChatInputWidgetHandler:249,264,315` |
| `== 1` exactly | "You have rights here" navigator states — deliberately *not* the owner | `HabboNavigator:415` (`== 1 && !isRoomOwner`), `RoomEventInfoCtrl:67` |
| `>= 2` | Dragging catalog furni into a **guild** room | `HabboCatalog:2834` (`isRoomOwner \|\| isGuildRoom && level >= 2`) |
| `>= 3` | Borrowing Builders Club furni; `:floor` opening the editor; pickup mode 1 on the info stand | `HabboCatalog:2864`, `ChatInputWidgetHandler:395`, `InfoStandFurniView:718` |
| `>= 4` | `:reload` / `:rollback`; the external-image widget's owner controls | `ChatInputWidgetHandler:344,350`, `ExternalImageWidgetHandler:107` |
| `== 5` exactly | The external-image widget's sender-name field | `ExternalImageWidget:145` |

Two shapes worth noticing. `== 1` is used to mean "has rights but is not the owner", so a server
that reported 1 for an owner would break the navigator's wording. And `== 5` means the server has
to send exactly `Moderator`, not merely "at least 4", for that one field to render.

The client offers placing furni from level 1, but Habbo's server refuses level 1 (plain "Give
rights" in a room without a group): the placement is answered with the `furni_placement_error`
dialog `${room.error.cant_set_not_owner}`, while moving, turning and using furni stay allowed. Ours
does the same unless `Turbo:Rooms:RightsHoldersCanPlaceFurni` is on; owners, a group homeroom's
admins (and members, when the group lets them decorate) and staff place either way.

## What this tells us about the design

1. **Owning and having rights in every room are not two permissions.** They are one — "controls
   every room", `room.control.any` — and its only client channel is `securityLevel >= 5`. So a
   group that grants it must carry security level 5 or the client and server will disagree about
   the same player.
2. **The level is a threshold, so a rank's permissions and its level can contradict each other.**
   A rank with `room.control.any` but security level 4 would let the server accept, in any room,
   actions the client never offers a button for. The rule `docs/permissions.md` §8 settled on: a
   node the client gates on a level *implies* that level, and the meta `client.security_level` is
   a floor, not a ceiling.
3. **`roomControllerLevel` is a single number with exact-match readers**, so it cannot carry a
   permission set. Room-scoped staff power has to arrive as `Moderator = 5`, which is what
   `RoomSecurityModule.GetControllerLevelAsync` returns for a player holding `room.control.any`.
4. **Rights can change live.** Re-sending `UserRights` is enough, so a rank edit does not need
   the player to reconnect — which the plan's "directory → presence → player" reload path already
   assumed.
5. **Some permissions are invisible to the client's levels**: `room.furni.steal`,
   `room.enter.locked`, `room.enter.full`, `room.enter.hidden`, and `room.floorplan.large`, which
   the client sees only as the `BUILDER_AT_WORK` perk. No level gate asks about them, so their
   server gate is the only thing that enforces them.
6. **Nothing the client asks needs a per-player permission list.** It needs one number, one
   boolean (`isAmbassador`) and one perk list. Per-player grants and revokes are therefore
   entirely a server-side concept whose only visible effect is the level and perks they resolve
   to — which is why the node list goes only to a client that asks for it (`permission.nodes`,
   `docs/permissions.md` §8).

## Caveats

- This is the **Flash** client, read before the official JavaScript client (`habbo-js`,
  `habbo-js/com/sulake/habbo/...`) replaced it as the reference for client behaviour: check a
  site there before relying on it. nitro-next may gate differently or not at all; where they
  disagree, the server satisfies the official client.
- Obfuscated file names (`handler/§_-E1f§.as`, `handler/§_-J2H§.as`, `handler/§_-N2v§.as`) are
  quoted as-is; the surrounding code says what they do, the class names do not.
- A handful of level-4 sites are debug or campaign tooling (`:csmm`, snow war, variable-fx icons)
  that this server has no equivalent for. They are listed for completeness, not as work.
