# Wired of Client Build 140

- [How this was checked](#how-this-was-checked)
- [The boxes](#the-boxes)
- [Windows](#windows)
- [Context menus](#context-menus)
- [The camera](#the-camera)
- [Groups](#groups)
- [Movement, effects, speech and sound](#movement-effects-speech-and-sound)
- [Errors](#errors)
- [Not known](#not-known)

What client build 140 added to wired: windows of the room's own, buttons in the client's menus, a
camera wired can take, and twelve other boxes.

## How this was checked

The messages, the editors' params and the operations were read from the official JavaScript client
of build 140 (`habbo-js`) and its `ExternalTexts`. The windows and their boxes were then recorded
on Habbo (official client capture 2026-12-17, WIN63-202612171457): `wf_ui_notification`,
`wf_ui_warning`, `wf_ui_confirmation`, `wf_ui_keyboard`, Open UI, Close UI, both "UI is open"
conditions, UI Input received and UI Closed. Their editor replies are in
`WiredOfficialEditorContractTests`, with the newer one of User Walks On Furni. Pet Walks to Furni,
User clicks context menu and Context Menu Item opened fresh on Habbo on 2026-12-19 (client
WIN63-202612181410, read through QX), and their replies joined them; the ten above opened as before.
The other boxes were not for sale then: what Habbo's server does with them is taken from the
texts, and where they say nothing the choice is ours and is listed under [Not known](#not-known).
Later on 2026-12-21 Builders Club sold the camera boxes (the ten effects, both conditions and User
Skips Camera Control), User Walks to Furni, Play Trax Sound, the Cutscene Choices window and the
Camera Disabler (client WIN63-202612181410-370497333, read through QX). Their fresh editors joined
`WiredOfficialEditorContractTests`, and each was run; what that showed is marked (2026-12-21)
below. On 2026-12-23 it sold the three group boxes too (client WIN63-202612211259); what they and
Play Trax Sound showed then is marked (2026-12-23). Later that day it sold the last five: Move Furni
Towards, Set Speech Visibility, Give User Effect and both User Has Effect. What is said of them below
is what they did (same client), unless it says otherwise. Only the sandbox box has not been for sale.

## The boxes

| Type | Code | Furni | Habbo's name | Box here |
|---|---|---|---|---|
| Effect | 65 | `wf_act_invite_group` | Invite to Group | `WiredActionInviteToGroup` |
| Effect | 66 | `wf_act_remove_group` | Remove from Group | `WiredActionRemoveFromGroup` |
| Effect | 67 | `wf_act_open_ui` | Open UI | `WiredActionOpenUi` |
| Effect | 68 | `wf_act_close_ui` | Close UI | `WiredActionCloseUi` |
| Effect | 70 | `wf_act_cine_stop_camera` | Stop Camera Control | `WiredActionCinematicStopCamera` |
| Effect | 71 | `wf_act_cine_camera_shake` | Camera Shake | `WiredActionCinematicCameraShake` |
| Effect | 72 | `wf_act_cine_move_camera` | Move Camera to Location | `WiredActionCinematicMoveCamera` |
| Effect | 73 | `wf_act_cine_follow_object` | Camera Follows Object | `WiredActionCinematicFollowObject` |
| Effect | 74 | `wf_act_cine_zoom_camera` | Zoom Camera | `WiredActionCinematicZoomCamera` |
| Effect | 75 | `wf_act_cine_camera_fx` | Camera FX | `WiredActionCinematicCameraFx` |
| Effect | 76 | `wf_act_cine_control_camera` | Control User Camera | `WiredActionCinematicControlCamera` |
| Effect | 77 | `wf_act_pet_move` | Pet Walks to Furni | `WiredActionPetWalkToFurni` |
| Effect | 78 | `wf_act_user_walk_to_furni` | User Walks to Furni | `WiredActionUserWalkToFurni` |
| Effect | 79 | `wf_act_cine_darkness` | Darkness & Spotlight | `WiredActionCinematicDarkness` |
| Effect | 80 | `wf_act_cine_speech` | Cinematic Speech | `WiredActionCinematicSpeech` |
| Effect | 81 | `wf_act_move_furni_towards` | Move Furni Towards | `WiredActionMoveFurniTowards` |
| Effect | 82 | `wf_act_set_speech_visibility` | Set Speech Visibility | `WiredActionSetSpeechVisibility` |
| Effect | 83 | `wf_act_give_user_effect` | Give User Effect | `WiredActionGiveUserEffect` |
| Effect | 84 | `wf_act_give_user_effect_sandbox` | Give User Effect (sandbox) | `WiredActionGiveUserEffectSandbox` |
| Effect | 85 | `wf_act_play_trax_sound` | Play Trax Sound | `WiredActionPlayTraxSound` |
| Effect | 86 | `wf_act_cine_close_speech` | Close Cinematic Speech | `WiredActionCinematicCloseSpeech` |
| Condition | 47, 50 | `wf_cnd_ui_is_open`, `wf_cnd_ui_not_open` | UI is open | `WiredConditionUiIsOpen` |
| Condition | 48, 51 | `wf_cnd_cine_camera_controlled`, `wf_cnd_cine_no_camera_control` | Camera is Controlled | `WiredConditionCameraIsControlled` |
| Condition | 49, 52 | `wf_cnd_user_has_effect`, `wf_cnd_not_user_has_effect` | User Has Effect | `WiredConditionUserHasEffect` |
| Trigger | 31 | `wf_trg_group_membership` | Group Membership Changes | `WiredTriggerGroupMembership` |
| Trigger | 33 | `wf_trg_ui_input` | UI Input received | `WiredTriggerUiInput` |
| Trigger | 32 | `wf_trg_ui_closed` | UI Closed | `WiredTriggerUiClosed` |
| Trigger | 34 | `wf_trg_cine_skip_camera` | User Skips Camera Control | `WiredTriggerSkipCamera` |
| Trigger | 35 | `wf_trg_click_context_menu` | User clicks context menu | `WiredTriggerClickContextMenu` |
| Add-on | 2004 | `wf_xtra_context_menu_item` | Context Menu Item | `WiredAddonContextMenuItem` |

Each class's summary and `GetIntParamRules` hold its params, their bounds and their defaults. User
Walks On Furni (1) got one int of its own: "also trigger on each step across the same furni".

## Windows

`RoomWiredUiSystem` and the furni of `FurnitureWiredUiLogic`: `wf_ui_notification`,
`wf_ui_warning`, `wf_ui_confirmation`, `wf_ui_keyboard` and `wf_ui_cutscene_options`. Whoever may
modify wired edits one; the window's contents are the furni's extra data (`WiredUiData`).

Recorded on Habbo, except where it says otherwise:

- A fresh window has no texts and no group, and a warning has no second button. A fresh keyboard
  offers the four arrows and the space bar, with WASD bound to the arrows and repeat on.
- The room knows which windows it opened for whom. An input counts only for an open window that has
  it and only without a value; any other is answered with 2 (`Refused`) and changes nothing.
- An input that counts fires "UI Input received" first, with the window still open. Once those
  stacks have run, every window but the keyboard closes, the press is answered with 0 and "UI
  Closed" fires. When a stack closed or reopened the window meanwhile, the new one stays and the
  answer is 2.
- Windows of one Window Group show one at a time. "Close existing window", off in a fresh box, closes
  the open one first, also when it is the furni's own window, and "UI Closed" fires for it. Without
  it nothing opens.
- An open window keeps what it was opened with: saving its furni changes nothing about it, and
  neither does picking the furni up. The triggers that had picked the furni still fire for it.
- Title, message and labels are kept as written, spaces and line breaks included. So is a
  cutscene's choice, but one of spaces alone or with a line break is refused (2026-12-21).
- A fresh cutscene has one choice with no id and no text, and is not shown until it is saved with
  an identifier (2026-12-21). Its save is checked as the dialogs' are: identifiers of lowercase
  letters, digits and underscores, a choice id that may be empty, a pressed choice closing the
  window before its answer, any other input refused with 2.
- A window is shown with the placeholders of the stack that opens it filled in: a Variable
  Placeholder `$(id)` of `@user_id` showed the user's id in the message. That the title, the
  labels and a cutscene's choices take them too is inferred; the group, identifier and choice ids
  stay as written, as the inputs go by them.
- While WASD is bound, those four letters are no inputs of their own. A keyboard of nothing else is
  refused (error 19).
- The six boxes take only the furni of the windows above as picked furni. A save with any other, or
  with one that is not in the room, is refused as a whole with "Select UI furniture"
  (`require_ui_furniture`). With another furni source the picks are kept unread, whatever they are.
  For the two conditions and for `wf_ui_cutscene_options` this is inferred.
- UI Input received takes up to ten inputs the room has. It may be saved with none, or with one
  twice.
- "UI is open" counts the picked windows, all or any of them. With none picked it holds, and its
  "not" box does not. That a window counts when every one of the users has it open is inferred.
- `WiredEnvironment` names the inputs some trigger waits for; the client answers the others itself.
- A user may make `UiInputBurst` (6) presses at once and one more every `UiInputRefillMs` (100 ms).
  One past them gets no answer. A context menu press counts the same way, which is inferred.
- `UiMaxOpenWindows` windows per user is our own limit. Habbo opened 14 at once.

## Context menus

`RoomWiredSystem.ContextMenu`. A user's buttons end the answer to a click on them
(`WiredClickUserResponse`); a furni's are sent in a message of their own after the click
(`WiredFurniContextMenu`). A press is checked again from the start: that the item still stands, is
for this kind of user or furni, and that its conditions hold. It then fires "User clicks context
menu" with the item's button id, which no other item in the room may have.

A fresh Context Menu Item is for users, in the menu of every kind (floor and wall furni, users,
pets and bots, everyone and all pets), with no conditions. A condition reads the user who opens the
menu, the user it is opened on, or the furni it is opened on; nothing is picked in the box, and no
wall furni. Habbo names the clicked user twice in each slot's sources, and so does Turbo.

## The camera

`RoomWiredCinematicSystem`. The client plays the operations; the room keeps whose camera wired has,
what they may still do, and the speech cards they have open.

- Without control the client plays only Stop, Camera FX and Darkness & Spotlight. Any other
  operation is not sent then and counts as `CAMERA_NOT_CONTROLLED` in the room's monitor. Dizzy,
  Blind / Flash and Blur need control too.
- Control User Camera runs before the other effects of its stack, and after Stop Camera Control.
- What one execution plays for a user goes out as one `CinematicWired`, in the order played:
  Control, Shake, Move and Zoom of one stack came as one message (2026-12-21).
- Stop Camera Control is sent whether or not wired has the user's camera, with or without
  "stop effects" (2026-12-21).
- Walking and using furni are refused by the room while the box does not leave them to the user. So
  is talking without the chat bar, which shows only while room speech stays visible: Habbo dropped
  what the user said, and "User Says Keyword" did not hear it (2026-12-21). The zoom and the clicks
  on users and furni are the client's alone: Habbo's room answered both clicks, and fired the boxes
  on them, under a box that left neither (`qlab-ctx74`, 2/2). Waving, dancing and signs are left to
  the user always.
- A user who is walking when Control User Camera runs without "Allow walking" stops on the tile they
  are stepping onto (`qlab-ctx71` c, 4/4). User Walks to Furni still walks them after it
  (2026-12-21).
- An effect that needs control tells the room's owner `camera_not_controlled` with the image
  `album1584/WIRD0.png` (`WiredConfig.ErrorNoticeImages`); the other wired errors carry WIRD2.
- "Skip" is taken from a user the box lets skip, and from anyone who may modify wired.
- A speech card ends once. The client names the ending ("Next", timeout, speaker gone) and the
  room checks that the card can have ended so: not before "Next" shows, not before its timeout.
  Closing, replacing and the endings the box ticks change the viewer's variable.

`@is_camera_controlled` is held by a user while wired has their camera.

## Groups

Invite to Group and Remove from Group take a group their saver owns, and call
`IGroupInvitationWiredGateway`, which the guilds register (`GuildInvitationWiredGateway`); with
none registered they do nothing. One user is invited
at most 10 times a minute ("Maximum 10 group invitations per user per minute"), counted per room.
A member of the group is passed over: thirteen invitations to one within 26 seconds sent nothing
and did not count (2026-12-23).

What a save keeps (2026-12-23):

- A group the saver does not own, one there is not, 0 and none at all are refused with
  `wiredfurni.error.group_not_owned`, for both effects.
- "Cancel group invitation if it exists" is on for any number but 0, and off when it is left out.
- The trigger takes any group, also one the saver is not in or there is not. Its text is read as a
  64-bit number and kept plainly (`007` as `7`); a text that is none becomes empty, the room's own
  group. Its join/leave number is pulled into 0 and 1. The Group Member conditions and Users In
  Group keep their text the same way.

"Group Membership Changes" fires for a user in the room, however they joined or left. An invitation
sent, answered or taken back, a member removed and the trigger firing have not been seen on Habbo:
that takes a second user (see [Not known](#not-known)).

## Movement, effects, speech and sound

- **Move Furni Towards** takes the shortest way (`WiredFurniPath`), so many tiles along, in one slide.
  Users and whatever a wired move could not put the furni on are in its way and gone round; what it
  can stand on it crosses. It goes onto a target it can be put on and stops beside one it cannot, a
  user or a floor switch among them, and it collides with nobody. Of a big target it goes to the
  first tile. With several targets each furni goes to one drawn every firing. Any number of tiles is
  saved: under 1 moves one, over 100 a hundred.
  - "Can Perform Movements" fails only when the target cannot be reached; beside the target already,
    or with no target, it passes.
  - A diagonal step needs one of the two tiles beside it free, but the last one, onto the target,
    neither. Of ways as short it takes one that ends in a straight step, then at every step the tile
    nearest the target as the crow flies, and of two as near the one further west, then north. That
    was worked out from recordings and gives where the furni went in 168 of 170.
- **User Walks to Furni** works only while wired has the user's camera, and walks the user there
  whether or not the box leaves walking to them (2026-12-21).
- **Give User Effect** writes `@wired_effect` at the next avatar cycle, to users and bots; a pet shows
  none. It offers "None" and the 27 effects of `WiredConfig.UserEffectIds`, in that order, and a save
  with any other is refused with `user_effect.invalid_effect`. With "Use selected effect furniture"
  each user gets the effect of one of the furni, drawn every firing. The picks must then all be effect
  furni (`user_effect.require_fx_furni`), but are not asked for when the furni come from the
  triggerer, a selector or a signal.
  - What is shown over a wired effect is the effect of swimming (29, 30), of a trap, of a freeze and of
    a teleport; the wired one is back after it. A trampoline's, a star shower's, a game team's and any
    other worn effect stay under it, and nothing is sent when they go on or off. `@effect` is the one
    shown.
  - The sandbox box takes any effect the hotel has
    (`docs/gamedata.md`, *Effect and pet numbers*) that `BlockedSandboxEffectIds` does not list.
- **User Has Effect** compares the effect shown, and passes for the effect of any of its furni.
- **Set Speech Visibility** is asked before the line goes out: the "User Says Keyword" stacks the
  line sets off are tried without running their effects, and only their audience gets the line, the
  speaker too only when they are in it. Staff who hold `chat.whisper.view_any` get it as well
  ([permissions](permissions.md)), which is not Habbo's. Bots' lines and whispers are left alone.
  It takes no delay (`wiredfurni.error.invalid_delay`). Two in one stack: the audiences add up, and
  each line has the colour of one of them, drawn at random.
- **Play Trax Sound** needs the pack's furni (`sound_set_N`) in the room, when it is saved and when
  it runs: a save without it is refused with `trax_sound.pack_not_in_room`, a pack the client does
  not have with `trax_sound.invalid_configuration`, and a run without it tells the owner
  `trax_pack_not_in_room` (2026-12-21). A sample's number is the client's (`WiredTraxPacks`):
  samples 3, 9 and 5 of pack 1 went out as 3, 9 and 5. A sample outside 1 to 9 is pulled into it by
  the save, and plays nothing when a variable gives it (2026-12-23). With several
  packs picked, each run draws one at random: three came out 39, 30 and 31 times in 100. A pick that
  is no pack is never drawn, and with no pack among the picks nothing plays (2026-12-23).

## Errors

The monitor's list ends with four more, ids 9 to 12: `GROUP_INVITATION_LIMIT`,
`CAMERA_NOT_CONTROLLED`, `CINEMATIC_SPEECH_LIMIT` (20 cards per user) and
`TRAX_PACK_NOT_IN_ROOM`. Habbo's monitor lists them so, the first three as warnings and the last as
an error (2026-12-23).

## Not known

- In what order buttons show; here by where their stacks stand.
- How many windows Habbo lets one user have open; 14 opened. What its answer 1 to a press says; here
  it is never sent.
- How the "UI is open" conditions count several users.
- What a skip does to the cards that are open; here they close and change nothing.
- Whether the effects of two stacks one execution runs share one `CinematicWired`; here they do.
- Whether talking is refused when the chat bar is ticked and room speech is not; here it is, as
  the client is sent no chat bar then. Shouting and whispering are refused alike.
- Which of several targets a camera goes to; here the first. Whether the camera may follow a wall
  furni; here it may.
- What decides between two ways as short for Move Furni Towards in 2 of 170 recordings, both among
  eight solid furni: Habbo's furni went round the other side of them than ours does.
- Which effects the sandbox of Give User Effect blocks on Habbo.
- What another user is sent of a line with Set Speech Visibility: one account recorded it.
- What the Set Speech Visibility of two stacks do to one line; here it is as two in one stack.
- Whether an invitation to someone who already has one, or who cannot join, counts towards the ten
  a minute; here it does.
- What a trigger, a condition or a selector whose text is 0, negative or past any group's id does
  in a room with a group; here it names no group.
