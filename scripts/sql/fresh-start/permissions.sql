-- Permission groups: the ranks, what each may do and which inherits which.
--
-- Needed: without a `default` group no player may do anything, not even talk.
--
-- How to run it: docs/database.md, "A new hotel's rows". It fills only an empty table, so it can be
-- run again and never brings back a row staff removed.

-- Rows that belong to others go in before them, since each asks whether the table of the others is
-- still empty, so foreign keys are not checked until the end.
SET FOREIGN_KEY_CHECKS = 0;

-- The permission groups (docs/permissions.md, section 13). The staff ladder sits on the security
-- levels Habbo's clients draw their staff tools by. `moderator` is denied room.control.any (it
-- moderates, it does not own every room), `moderator` and `admin` are denied room.furni.steal (their
-- wildcards would send every furni they pick up to their own inventory) and `admin` is denied
-- perk.navigator.phase_one. The groups are filled last: what hangs on them asks whether there are any.
INSERT INTO `permission_group_nodes` (`group_id`, `node`, `value`, `is_temporary`, `created_at`)
SELECT `seed`.*, 0, CURRENT_TIMESTAMP FROM (
    -- default
    SELECT 1 AS `group_id`, 'perk.habbo_club_offer_beta' AS `node`, 1 AS `value`
    UNION ALL SELECT 1, 'perk.call_on_helpers', 1
    UNION ALL SELECT 1, 'perk.navigator.phase_two', 1
    UNION ALL SELECT 1, 'perk.navigator.thumbnail_camera', 1
    UNION ALL SELECT 1, 'perk.mouse_zoom', 1
    UNION ALL SELECT 1, 'perk.citizen', 1
    UNION ALL SELECT 1, 'perk.camera', 1
    UNION ALL SELECT 1, 'chat.speak', 1
    UNION ALL SELECT 1, 'trade', 1
    -- vip
    UNION ALL SELECT 2, 'room.floorplan.large', 1
    -- ambassador
    UNION ALL SELECT 3, 'perk.no_video_offers', 1
    UNION ALL SELECT 3, 'chat.furni_chooser', 1
    UNION ALL SELECT 3, 'role.ambassador', 1
    -- helper
    UNION ALL SELECT 4, 'perk.vote_in_competitions', 1
    UNION ALL SELECT 4, 'perk.judge_chat_reviews', 1
    UNION ALL SELECT 4, 'perk.guide_tool', 1
    -- builder
    UNION ALL SELECT 5, 'chat.furni_chooser', 1
    UNION ALL SELECT 5, 'wired.menu', 1
    UNION ALL SELECT 5, 'room.furni.branding', 1
    UNION ALL SELECT 5, 'room.floorplan.large', 1
    UNION ALL SELECT 5, 'room.floorplan.save_without_club', 1
    -- events
    UNION ALL SELECT 6, 'chat.furni_chooser', 1
    UNION ALL SELECT 6, 'room.furni.vimeo_edit', 1
    UNION ALL SELECT 6, 'room.furni.youtube_any', 1
    UNION ALL SELECT 6, 'room.enter.full', 1
    UNION ALL SELECT 6, 'room.enter.locked', 1
    UNION ALL SELECT 6, 'room.event.edit_any', 1
    -- trial_moderator
    UNION ALL SELECT 7, 'perk.no_video_offers', 1
    UNION ALL SELECT 7, 'chat.style.staff', 1
    UNION ALL SELECT 7, 'room.enter.full', 1
    UNION ALL SELECT 7, 'room.enter.locked', 1
    UNION ALL SELECT 7, 'room.moderate.any', 1
    UNION ALL SELECT 7, 'moderation.tool', 1
    UNION ALL SELECT 7, 'command.log', 1
    UNION ALL SELECT 7, 'hotel.maintenance.bypass', 1
    UNION ALL SELECT 7, 'command.online', 1
    UNION ALL SELECT 7, 'command.follow', 1
    UNION ALL SELECT 7, 'command.whois', 1
    UNION ALL SELECT 7, 'command.roomalert', 1
    UNION ALL SELECT 7, 'command.alert', 1
    UNION ALL SELECT 7, 'command.warn', 1
    -- moderator
    UNION ALL SELECT 8, 'perk.no_video_offers', 1
    UNION ALL SELECT 8, 'chat.furni_chooser', 1
    UNION ALL SELECT 8, 'chat.style.staff', 1
    UNION ALL SELECT 8, 'guild.delete_any', 1
    UNION ALL SELECT 8, 'catalog.gift.hide_sender', 1
    UNION ALL SELECT 8, 'catalog.guild.any_group', 1
    UNION ALL SELECT 8, 'catalog.builders_club.without_membership', 1
    UNION ALL SELECT 8, 'wired.menu', 1
    UNION ALL SELECT 8, 'moderation.tool', 1
    UNION ALL SELECT 8, 'room.furni.steal', 0
    UNION ALL SELECT 8, 'room.control.any', 0
    UNION ALL SELECT 8, 'room.*', 1
    UNION ALL SELECT 8, 'command.online.list', 1
    UNION ALL SELECT 8, 'command.roomunmute', 1
    UNION ALL SELECT 8, 'command.roommute', 1
    UNION ALL SELECT 8, 'command.roomkickall', 1
    UNION ALL SELECT 8, 'command.summon', 1
    UNION ALL SELECT 8, 'command.unban', 1
    UNION ALL SELECT 8, 'command.ban', 1
    UNION ALL SELECT 8, 'command.disconnect', 1
    UNION ALL SELECT 8, 'command.tradelock', 1
    UNION ALL SELECT 8, 'command.silence', 1
    UNION ALL SELECT 8, 'command.safetylock', 1
    -- senior_moderator
    UNION ALL SELECT 9, 'room.control.any', 1
    UNION ALL SELECT 9, 'command.takebadge', 1
    UNION ALL SELECT 9, 'command.givebadge', 1
    UNION ALL SELECT 9, 'command.unloadroom', 1
    UNION ALL SELECT 9, 'command.eventalert', 1
    UNION ALL SELECT 9, 'command.hotelalert', 1
    UNION ALL SELECT 9, 'command.alert.mass', 1
    -- manager
    UNION ALL SELECT 10, 'navigator.staff_pick', 1
    UNION ALL SELECT 10, 'navigator.category.staff', 1
    UNION ALL SELECT 10, 'command.status', 1
    UNION ALL SELECT 10, 'command.giveitem', 1
    UNION ALL SELECT 10, 'command.give.mass', 1
    UNION ALL SELECT 10, 'command.give', 1
    UNION ALL SELECT 10, 'command.gift', 1
    -- admin
    UNION ALL SELECT 11, 'perk.navigator.phase_one', 0
    UNION ALL SELECT 11, 'room.furni.steal', 0
    UNION ALL SELECT 11, '*', 1
) AS `seed`
WHERE NOT EXISTS (SELECT 1 FROM `permission_groups`);

-- `vip` gets twice the hotel's default rooms and favourites, and five times its friends.
INSERT INTO `permission_group_meta` (`group_id`, `meta_key`, `value`, `is_temporary`, `created_at`)
SELECT `seed`.*, 0, CURRENT_TIMESTAMP FROM (
    -- vip
    SELECT 2 AS `group_id`, 'limit.favourite_rooms' AS `meta_key`, '60' AS `value`
    UNION ALL SELECT 2, 'limit.rooms', '100'
    UNION ALL SELECT 2, 'limit.friends', '500'
    -- admin
    UNION ALL SELECT 11, 'client.security_level', '8'
) AS `seed`
WHERE NOT EXISTS (SELECT 1 FROM `permission_groups`);

-- Which group inherits which: group, parent.
INSERT INTO `permission_group_parents` (`group_id`, `parent_group_id`, `created_at`)
SELECT `seed`.*, CURRENT_TIMESTAMP FROM (
    -- vip
    SELECT 2 AS `group_id`, 1 AS `parent_group_id`
    -- ambassador
    UNION ALL SELECT 3, 1
    -- helper
    UNION ALL SELECT 4, 3
    -- builder
    UNION ALL SELECT 5, 1
    -- events
    UNION ALL SELECT 6, 1
    -- trial_moderator
    UNION ALL SELECT 7, 4
    -- moderator
    UNION ALL SELECT 8, 7
    -- senior_moderator
    UNION ALL SELECT 9, 8
    -- manager
    UNION ALL SELECT 10, 6
    UNION ALL SELECT 10, 5
    UNION ALL SELECT 10, 9
    -- admin
    UNION ALL SELECT 11, 10
) AS `seed`
WHERE NOT EXISTS (SELECT 1 FROM `permission_groups`);

-- The groups themselves.
INSERT INTO `permission_groups` (`id`, `name`, `display_name`, `weight`, `created_at`)
SELECT `seed`.*, CURRENT_TIMESTAMP FROM (
    SELECT 1 AS `id`, 'default' AS `name`, 'Default' AS `display_name`, 0 AS `weight`
    UNION ALL SELECT 2, 'vip', 'VIP', 10
    UNION ALL SELECT 3, 'ambassador', 'Ambassador', 20
    UNION ALL SELECT 4, 'helper', 'Helper', 30
    UNION ALL SELECT 5, 'builder', 'Builder', 35
    UNION ALL SELECT 6, 'events', 'Event Staff', 40
    UNION ALL SELECT 7, 'trial_moderator', 'Trial Moderator', 45
    UNION ALL SELECT 8, 'moderator', 'Moderator', 50
    UNION ALL SELECT 9, 'senior_moderator', 'Senior Moderator', 60
    UNION ALL SELECT 10, 'manager', 'Manager', 70
    UNION ALL SELECT 11, 'admin', 'Administrator', 100
) AS `seed`
WHERE NOT EXISTS (SELECT 1 FROM `permission_groups`);

SET FOREIGN_KEY_CHECKS = 1;
