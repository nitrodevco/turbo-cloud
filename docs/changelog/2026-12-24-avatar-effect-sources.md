---
title: "An avatar's effect says what put it on"
date: 2026-12-24
pr: turbo-cloud@a15d59867
breaks: yes
who: "plugins that read IRoomAvatar.EffectBeforeFreeze, or implement IRoomAvatar or IFurnitureFloorLogic themselves (a fake in a test, usually). Plugins that go through IRoomTurn, RoomUser and FurniLogic are not affected."
---

**What**: `IRoomAvatar.EffectSource` (`AvatarEffectSource`: `Kept`, `Area`, `Water`, `Trap`, `Freeze`,
`Teleport`) says what put the worn effect on, `EffectCoversWired` whether it is shown over a wired
effect, and `KeptEffectId` what the avatar goes back to when a trap, a freeze or a teleport ends.
`EffectEndsAtMs` and `HeldUntilMs` are the times a trap ends its effect and lets the avatar walk.
`SetEffect` takes a source and an end; called with an effect alone it still puts on one to keep.
`IFurnitureFloorLogic` gains `TurnsAvatarTo` (a treadmill turns who steps onto it) and
`OnStepAcrossAsync` (a step from one tile of a furni to another of its tiles).

New to the hotel: the furni logics `effect_trap` and `effect_area_directional`, and the permission
`chat.whisper.view_any`, whose holder sees every whisper in the room they are in.
`IAvatarEffectPolicy.Wear` is asked about a trap's effect as about any other.

**Breaks plugins**: `IRoomAvatar.EffectBeforeFreeze` is gone, so a plugin that reads it no longer
compiles, nor does a class of its own that implements either interface without the new members.

**Action**: read `KeptEffectId` where `EffectBeforeFreeze` was, and add the new members to a fake:
`docs/upgrading.md`, "Avatar effects".
