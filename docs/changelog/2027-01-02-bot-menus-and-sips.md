---
title: "Hotel API: a bot's menu and a sip of a drink"
date: 2027-01-02
pr: turbo-cloud@c2f0d2813
breaks: no
who: "plugins that drive bots or players' avatars."
---

**What**: `hotel.Bots.SetMenuAsync` puts links and navigator searches in a placed bot's menu, and
`hotel.Rooms.UseHandItemAsync` has a player take one sip of the drink in their hand. The fakes keep
both (`FakeBot.Menu`, `FakePlayer.HandItem`, `FakeRooms.HandItemUses`).

**Action**: none; `docs/hotel-api.md`, "The areas". A plugin with its own implementation of
`IHotelBots` or `IHotelRooms` adds the method.
