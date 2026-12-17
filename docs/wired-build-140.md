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
camera wired can take, and fifteen other boxes.

## How this was checked

The messages, the editors' params and the operations were read from the official JavaScript client
of build 140 (`habbo-js`) and its `ExternalTexts`. Nothing here was recorded on Habbo: what its
server does is taken from the texts, and where they say nothing the choice is ours and is listed
under [Not known](#not-known).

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

- The room knows which windows it opened for whom. An input counts only for an open window that has
  it, is answered either way, and fires "UI Input received". Every window but the keyboard closes
  with it.
- Windows of one Window Group show one at a time: "Close existing window" closes the open one, and
  without it the new one does not open.
- `WiredEnvironment` names the inputs some trigger waits for; the client answers the others itself.
- Limits, all in `WiredConfig`: `UiMaxOpenWindows` windows per user, `UiInputLimit` inputs per
  `UiInputWindowMs`. A context menu press counts against the same limit.

## Context menus

`RoomWiredSystem.ContextMenu`. A user's buttons end the answer to a click on them
(`WiredClickUserResponse`); a furni's are sent in a message of their own after the click
(`WiredFurniContextMenu`). A press is checked again from the start: that the item still stands, is
for this kind of user or furni, and that its conditions hold. It then fires "User clicks context
menu" with the item's button id, which no other item in the room may have.

## The camera

`RoomWiredCinematicSystem`. The client plays the operations; the room keeps whose camera wired has,
what they may still do, and the speech cards they have open.

- Without control the client plays only Stop, Camera FX and Darkness & Spotlight. Any other
  operation is not sent then and counts as `CAMERA_NOT_CONTROLLED` in the room's monitor. Dizzy,
  Blind / Flash and Blur need control too.
- Control User Camera runs before the other effects of its stack, and after Stop Camera Control.
- Walking, clicking users and furni, and using furni are refused by the room while the box does not
  leave them to the user. The chat bar and the zoom are the client's alone.
- "Skip" is taken from a user the box lets skip, and from anyone who may modify wired.
- A speech card ends once. The client names the ending ("Next", timeout, speaker gone) and the
  room checks that the card can have ended so: not before "Next" shows, not before its timeout.
  Closing, replacing and the endings the box ticks change the viewer's variable.

`@is_camera_controlled` is held by a user while wired has their camera.

## Groups

Invite to Group and Remove from Group take a group their saver owns, and call
`IGroupInvitationWiredGateway`. With no gateway registered they do nothing. One user is invited
at most 10 times a minute ("Maximum 10 group invitations per user per minute"), counted per room.

"Group Membership Changes" fires for a user in the room, however they joined or left.

## Movement, effects, speech and sound

- **Move Furni Towards** takes the shortest way past whatever a wired move could not put the furni
  on, so many tiles along, in one slide.
- **User Walks to Furni** works only while wired has the user's camera.
- **Give User Effect** writes `@wired_effect`. What it offers is `WiredConfig.UserEffectIds`, or the
  hotel's effect boxes (`fxbox_*`) when that is empty. The sandbox box takes any effect up to
  `MaxEffectId` that `BlockedSandboxEffectIds` does not list.
- **Set Speech Visibility** is asked before the line goes out: the "User Says Keyword" stacks the
  line sets off are tried without running their effects, and only their audience and the speaker
  get the line. Bots' lines and whispers are left alone.
- **Play Trax Sound** needs the pack's furni (`sound_set_N`) in the room, when it is saved and when
  it runs. A sample's number is the client's (`WiredTraxPacks`).

## Errors

The monitor's list ends with four more, ids 9 to 12: `GROUP_INVITATION_LIMIT`,
`CAMERA_NOT_CONTROLLED`, `CINEMATIC_SPEECH_LIMIT` (20 cards per user) and
`TRAX_PACK_NOT_IN_ROOM`. The ids and texts are the client's; the names are inferred.

## Not known

- What a fresh Context Menu Item is for; here floor furni, wall furni and users, not pets or bots.
- Which sources its conditions may read; here the furni clicked and the furni picked.
- In what order buttons show; here by where their stacks stand.
- Habbo's limits on open windows and inputs.
- What a skip does to the cards that are open; here they close and change nothing.
- Which of several targets a camera goes to; here the first. Whether the camera may follow a wall
  furni; here it may.
- Whether Move Furni Towards goes diagonally; here it does, and users are in its way.
- Which effects Give User Effect offers on Habbo, and which its sandbox blocks.
- What several Set Speech Visibility boxes do to one line; here their audiences add up and the
  first colour wins.
- What a sample number outside 1 to 9 from a variable plays; here nothing.
