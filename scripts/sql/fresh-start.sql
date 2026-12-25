-- Fresh start, for a new hotel and for one that begins again. Two parts:
--
-- 1. Removes every player and everything they own or left behind (rooms, furniture, pets, bots,
--    guilds, friends, messages, badges, wallets, achievements, sanctions, logs, sign-ins), and
--    resets the ids. Keeps the hotel's setup: the catalog, furniture and badge definitions,
--    currency types, permission groups, room models, navigator categories, pet breeds, chat
--    styles, guild badge parts and colours, and the migration history.
-- 2. Gives the hotel what it starts with: permission groups, currencies, chat styles, pet breeds,
--    guild badge parts and the rest. Only a table with no rows at all is filled, so what staff
--    changed or removed stays that way.
--
-- A new hotel runs it once, after `Turbo.Main migrate` made the tables and before the first start:
-- the migrations make tables and put nothing in them. A hotel that keeps its players and only lacks
-- what a newer version starts with runs part 2 alone, from its heading to the end of the file.
--
-- Stop the server first: grains hold player and room state in memory and would write it back.
-- Back up first: there is no undo. Works on MariaDB and MySQL 8.
--
-- Afterwards no one has panel access. If the owner is named (TURBO_OWNER_NAME or
-- TURBO_OWNER_DISCORD_ID), they become the owner again when they sign up and get their setup link
-- in the server log. Otherwise: make a player, give them their groups, and print a setup
-- link from the server console (adminsetup <name>).

-- == Part 1: the players go

SET FOREIGN_KEY_CHECKS = 0;

-- Rooms and what is in them
TRUNCATE TABLE room_bans;
TRUNCATE TABLE room_chatlogs;
TRUNCATE TABLE room_entry_logs;
TRUNCATE TABLE room_events;
TRUNCATE TABLE room_filter_words;
TRUNCATE TABLE room_mutes;
TRUNCATE TABLE room_ratings;
TRUNCATE TABLE room_rights;
TRUNCATE TABLE furniture;
TRUNCATE TABLE builders_club_furniture;
TRUNCATE TABLE bots;
TRUNCATE TABLE pets;
TRUNCATE TABLE pet_nutrition_operations;
TRUNCATE TABLE pet_respect_operations;
TRUNCATE TABLE guild_members;
TRUNCATE TABLE guilds;
TRUNCATE TABLE rooms;

-- Friends and messages
TRUNCATE TABLE messenger_blocked;
TRUNCATE TABLE messenger_categories;
TRUNCATE TABLE messenger_friends;
TRUNCATE TABLE messenger_ignored;
TRUNCATE TABLE messenger_messages;
TRUNCATE TABLE messenger_requests;

-- Achievements and respect
TRUNCATE TABLE achievement_audit;
TRUNCATE TABLE achievement_distinct_values;
TRUNCATE TABLE achievement_facts;
TRUNCATE TABLE achievement_progress;
TRUNCATE TABLE achievement_projections;
TRUNCATE TABLE achievement_wallet_receipts;
TRUNCATE TABLE human_respect_operations;
TRUNCATE TABLE human_respect_participant_receipts;

-- The players and everything of theirs
TRUNCATE TABLE player_badges;
TRUNCATE TABLE player_bonus_rare_progress;
TRUNCATE TABLE player_chat_styles_owned;
TRUNCATE TABLE player_club_gifts;
TRUNCATE TABLE player_currencies;
TRUNCATE TABLE player_discord_links;
TRUNCATE TABLE player_favorite_rooms;
TRUNCATE TABLE player_navigator_collapsed_categories;
TRUNCATE TABLE player_navigator_saved_searches;
TRUNCATE TABLE player_navigator_view_modes;
TRUNCATE TABLE player_outfits;
TRUNCATE TABLE player_permission_groups;
TRUNCATE TABLE player_permission_meta;
TRUNCATE TABLE player_permission_nodes;
TRUNCATE TABLE player_sanctions;
TRUNCATE TABLE player_settings;
TRUNCATE TABLE player_subscriptions;
TRUNCATE TABLE player_unseen_items;
TRUNCATE TABLE ltd_raffle_entries;
TRUNCATE TABLE security_tickets;
TRUNCATE TABLE web_sessions;
TRUNCATE TABLE admin_passkeys;
TRUNCATE TABLE players;

-- Logs and audits about players
TRUNCATE TABLE command_logs;
TRUNCATE TABLE permission_audit;
TRUNCATE TABLE performance_logs;

SET FOREIGN_KEY_CHECKS = 1;

-- Limited editions were sold to players who are gone: every series is unsold again.
UPDATE ltd_series SET remaining_quantity = total_quantity, has_raffle_finished = 0;

-- == Part 2: what a hotel starts with
--
-- Rows that belong to others (a group's nodes, a track's prizes) go in before them, since each asks
-- whether the table of the others is still empty; the keys between them are checked again at the end.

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

-- The three currencies the client always draws in the purse. type 1 is credits, 4 activity points.
INSERT INTO `currency_types` (`id`, `name`, `type`, `activity_point_type`, `enabled`, `created_at`)
SELECT `seed`.*, 1, CURRENT_TIMESTAMP FROM (
    SELECT 1 AS `id`, 'credits' AS `name`, 1 AS `type`, NULL AS `activity_point_type`
    UNION ALL SELECT 2, 'duckets', 4, 0
    UNION ALL SELECT 3, 'diamonds', 4, 5
) AS `seed`
WHERE NOT EXISTS (SELECT 1 FROM `currency_types`);

-- Every chat bubble the client ships (its chatstyles_xml), flagged as the client flags them. The NFT
-- styles (1000-9999) are purchasable and the staff bubble is staff-only, which the client leaves to
-- the server.
INSERT INTO `player_chat_styles` (
    `client_style_id`, `ambassador_only`, `club_only`, `name`, `purchasable`, `staff_only`, `system`,
    `allow_html`, `notification`, `sort_order`, `staff_overrideable`, `created_at`
)
SELECT `seed`.*, 0, 0, 0, 0, CURRENT_TIMESTAMP FROM (
    SELECT 0 AS `client_style_id`, 0 AS `ambassador_only`, 0 AS `club_only`, 'normal' AS `name`,
        0 AS `purchasable`, 0 AS `staff_only`, 0 AS `system`
    UNION ALL SELECT 1, 0, 0, 'generic', 0, 0, 1
    UNION ALL SELECT 2, 0, 0, 'bot', 0, 0, 1
    UNION ALL SELECT 3, 0, 0, 'normal_red', 0, 0, 0
    UNION ALL SELECT 4, 0, 0, 'normal_blue', 0, 0, 0
    UNION ALL SELECT 5, 0, 0, 'normal_yellow', 0, 0, 0
    UNION ALL SELECT 6, 0, 0, 'normal_green', 0, 0, 0
    UNION ALL SELECT 7, 0, 0, 'normal_grey', 0, 0, 0
    UNION ALL SELECT 8, 0, 0, 'fortune_teller', 0, 0, 1
    UNION ALL SELECT 9, 0, 1, 'zombie_hand', 0, 0, 0
    UNION ALL SELECT 10, 0, 1, 'skeleton', 0, 0, 0
    UNION ALL SELECT 11, 0, 1, 'normal_sky_blue', 0, 0, 0
    UNION ALL SELECT 12, 0, 1, 'normal_pink', 0, 0, 0
    UNION ALL SELECT 13, 0, 1, 'normal_purple', 0, 0, 0
    UNION ALL SELECT 14, 0, 1, 'normal_dark_yellow', 0, 0, 0
    UNION ALL SELECT 15, 0, 1, 'normal_dark_turquoise', 0, 0, 0
    UNION ALL SELECT 16, 0, 1, 'hearts', 0, 0, 0
    UNION ALL SELECT 17, 0, 1, 'gothicrose', 0, 0, 0
    UNION ALL SELECT 19, 0, 1, 'piglet', 0, 0, 0
    UNION ALL SELECT 20, 0, 1, 'sausagedog', 0, 0, 0
    UNION ALL SELECT 21, 0, 1, 'firingmylazer', 0, 0, 0
    UNION ALL SELECT 22, 0, 1, 'dragon', 0, 0, 0
    UNION ALL SELECT 23, 0, 0, 'staff', 0, 1, 0
    UNION ALL SELECT 24, 0, 1, 'bats', 0, 0, 0
    UNION ALL SELECT 25, 0, 1, 'console', 0, 0, 0
    UNION ALL SELECT 26, 0, 1, 'steampunk_pipe', 0, 0, 0
    UNION ALL SELECT 27, 0, 1, 'storm', 0, 0, 0
    UNION ALL SELECT 28, 0, 0, 'parrot', 0, 0, 1
    UNION ALL SELECT 29, 0, 1, 'pirate', 0, 0, 0
    UNION ALL SELECT 30, 0, 0, 'bot_guide', 0, 0, 1
    UNION ALL SELECT 31, 0, 0, 'bot_rentable', 0, 0, 1
    UNION ALL SELECT 32, 0, 0, 'skelestock', 0, 0, 1
    UNION ALL SELECT 33, 0, 0, 'bot_frank_large', 0, 0, 1
    UNION ALL SELECT 34, 0, 0, 'notification', 0, 0, 1
    UNION ALL SELECT 35, 0, 0, 'goat', 0, 0, 1
    UNION ALL SELECT 36, 0, 0, 'santa', 0, 0, 1
    UNION ALL SELECT 37, 1, 0, 'ambassador', 0, 0, 0
    UNION ALL SELECT 38, 0, 0, 'radio', 0, 0, 1
    UNION ALL SELECT 120, 0, 0, 'snowstorm_red', 0, 0, 1
    UNION ALL SELECT 121, 0, 0, 'snowstorm_blue', 0, 0, 1
    UNION ALL SELECT 130, 0, 0, 'wired_team_red', 0, 0, 1
    UNION ALL SELECT 131, 0, 0, 'wired_team_blue', 0, 0, 1
    UNION ALL SELECT 132, 0, 0, 'wired_team_yellow', 0, 0, 1
    UNION ALL SELECT 133, 0, 0, 'wired_team_green', 0, 0, 1
    UNION ALL SELECT 200, 0, 0, 'notification_red', 0, 0, 1
    UNION ALL SELECT 201, 0, 0, 'notification_green', 0, 0, 1
    UNION ALL SELECT 202, 0, 0, 'notification_blue', 0, 0, 1
    UNION ALL SELECT 210, 0, 0, 'notification_alert', 0, 0, 1
    UNION ALL SELECT 211, 0, 0, 'notification_info', 0, 0, 1
    UNION ALL SELECT 212, 0, 0, 'notification_warning', 0, 0, 1
    UNION ALL SELECT 220, 0, 0, 'notification_wrong', 0, 0, 1
    UNION ALL SELECT 221, 0, 0, 'notification_wrong_circle', 0, 0, 1
    UNION ALL SELECT 222, 0, 0, 'notification_correct', 0, 0, 1
    UNION ALL SELECT 223, 0, 0, 'notification_correct_circle', 0, 0, 1
    UNION ALL SELECT 224, 0, 0, 'notification_question_mark', 0, 0, 1
    UNION ALL SELECT 225, 0, 0, 'notification_question_mark_circle', 0, 0, 1
    UNION ALL SELECT 226, 0, 0, 'notification_arrow_up', 0, 0, 1
    UNION ALL SELECT 227, 0, 0, 'notification_arrow_up_circle', 0, 0, 1
    UNION ALL SELECT 228, 0, 0, 'notification_arrow_down', 0, 0, 1
    UNION ALL SELECT 229, 0, 0, 'notification_arrow_down_circle', 0, 0, 1
    UNION ALL SELECT 250, 0, 0, 'notification_skull', 0, 0, 1
    UNION ALL SELECT 251, 0, 0, 'notification_skull_2', 0, 0, 1
    UNION ALL SELECT 252, 0, 0, 'notification_magnifier', 0, 0, 1
    UNION ALL SELECT 1000, 0, 0, 'nft_habbo_avatar_bronze', 1, 0, 0
    UNION ALL SELECT 1001, 0, 0, 'nft_habbo_avatar_gold', 1, 0, 0
    UNION ALL SELECT 1002, 0, 0, 'nft_habbo_avatar_diamond', 1, 0, 0
    UNION ALL SELECT 1003, 0, 0, 'nft_habbo_avatar_rainbow', 1, 0, 0
    UNION ALL SELECT 1004, 0, 0, 'nft_habbo_avatar_trippy', 1, 0, 0
    UNION ALL SELECT 1005, 0, 0, 'nft_habbo_avatar_ultra_trippy', 1, 0, 0
    UNION ALL SELECT 1006, 0, 0, 'nft_mvhq', 1, 0, 0
    UNION ALL SELECT 1007, 0, 0, 'nft_metakey', 1, 0, 0
    UNION ALL SELECT 1010, 0, 0, 'nft_crafted_habbo_avatar', 1, 0, 0
    UNION ALL SELECT 1011, 0, 0, 'nft_balloon_orange', 1, 0, 0
    UNION ALL SELECT 1012, 0, 0, 'nft_balloon_blue', 1, 0, 0
    UNION ALL SELECT 1013, 0, 0, 'nft_origami_orange', 1, 0, 0
    UNION ALL SELECT 1014, 0, 0, 'nft_origami_blue', 1, 0, 0
    UNION ALL SELECT 1015, 0, 0, 'nft_chocolate_dark', 1, 0, 0
    UNION ALL SELECT 1016, 0, 0, 'nft_chocolate_white', 1, 0, 0
    UNION ALL SELECT 1017, 0, 0, 'nft_clay', 1, 0, 0
    UNION ALL SELECT 1018, 0, 0, 'nft_scroll', 1, 0, 0
    UNION ALL SELECT 1019, 0, 0, 'nft_pillow', 1, 0, 0
    UNION ALL SELECT 1020, 0, 0, 'nft_bobba', 1, 0, 0
    UNION ALL SELECT 1021, 0, 0, 'nft_pinktube', 1, 0, 0
    UNION ALL SELECT 1022, 0, 0, 'nft_keycaps', 1, 0, 0
    UNION ALL SELECT 1023, 0, 0, 'nft_xmas22', 1, 0, 0
    UNION ALL SELECT 1024, 0, 0, 'nft_rocky', 1, 0, 0
    UNION ALL SELECT 1025, 0, 0, 'nft_ice', 1, 0, 0
    UNION ALL SELECT 1026, 0, 0, 'nft_aurora', 1, 0, 0
    UNION ALL SELECT 1027, 0, 0, 'nft_money', 1, 0, 0
    UNION ALL SELECT 10000, 0, 0, 'recycled', 1, 0, 0
) AS `seed`
WHERE NOT EXISTS (SELECT 1 FROM `player_chat_styles`);

-- Every palette the client can draw each pet type in, from the pet asset bundles (palettes that are
-- only a part, such as hair, tail or hats, are left out). Types follow the client's pet.configuration.
INSERT INTO `pet_breeds` (
    `type_id`, `palette_id`, `breed_id`, `color_tag`, `rarity_level`, `sellable`, `rare`, `created_at`
)
SELECT `seed`.*, 0, 1, 0, CURRENT_TIMESTAMP FROM (
    SELECT 0 AS `type_id`, 0 AS `palette_id`, 0 AS `breed_id`, -1 AS `color_tag`
    UNION ALL SELECT 0, 1, 1, -1 UNION ALL SELECT 0, 2, 2, -1 UNION ALL SELECT 0, 3, 3, -1
    UNION ALL SELECT 0, 4, 4, -1 UNION ALL SELECT 0, 5, 5, -1 UNION ALL SELECT 0, 6, 6, -1
    UNION ALL SELECT 0, 7, 7, -1 UNION ALL SELECT 0, 8, 8, -1 UNION ALL SELECT 0, 9, 9, -1
    UNION ALL SELECT 0, 10, 10, -1 UNION ALL SELECT 0, 11, 11, -1 UNION ALL SELECT 0, 12, 12, -1
    UNION ALL SELECT 0, 13, 13, -1 UNION ALL SELECT 0, 14, 14, -1 UNION ALL SELECT 0, 15, 15, -1
    UNION ALL SELECT 0, 16, 16, -1 UNION ALL SELECT 0, 17, 17, -1 UNION ALL SELECT 0, 18, 18, -1
    UNION ALL SELECT 0, 19, 19, -1 UNION ALL SELECT 0, 20, 20, -1 UNION ALL SELECT 0, 21, 21, -1
    UNION ALL SELECT 0, 22, 22, -1 UNION ALL SELECT 0, 23, 23, -1 UNION ALL SELECT 0, 24, 24, -1
    UNION ALL SELECT 1, 0, 0, -1 UNION ALL SELECT 1, 1, 1, -1 UNION ALL SELECT 1, 2, 2, -1
    UNION ALL SELECT 1, 3, 3, -1 UNION ALL SELECT 1, 4, 4, -1 UNION ALL SELECT 1, 5, 5, -1
    UNION ALL SELECT 1, 6, 6, -1 UNION ALL SELECT 1, 7, 7, -1 UNION ALL SELECT 1, 8, 8, -1
    UNION ALL SELECT 1, 9, 9, -1 UNION ALL SELECT 1, 10, 10, -1 UNION ALL SELECT 1, 11, 11, -1
    UNION ALL SELECT 1, 12, 12, -1 UNION ALL SELECT 1, 13, 13, -1 UNION ALL SELECT 1, 14, 14, -1
    UNION ALL SELECT 1, 15, 15, -1 UNION ALL SELECT 1, 16, 16, -1 UNION ALL SELECT 1, 17, 17, -1
    UNION ALL SELECT 1, 18, 18, -1 UNION ALL SELECT 1, 19, 19, -1 UNION ALL SELECT 1, 20, 20, -1
    UNION ALL SELECT 1, 21, 21, -1 UNION ALL SELECT 1, 22, 22, -1 UNION ALL SELECT 1, 23, 23, -1
    UNION ALL SELECT 1, 24, 24, -1
    UNION ALL SELECT 2, 0, 0, -1 UNION ALL SELECT 2, 1, 1, -1 UNION ALL SELECT 2, 2, 2, -1
    UNION ALL SELECT 2, 3, 3, -1 UNION ALL SELECT 2, 4, 4, -1 UNION ALL SELECT 2, 5, 5, -1
    UNION ALL SELECT 2, 6, 6, -1 UNION ALL SELECT 2, 7, 7, -1 UNION ALL SELECT 2, 8, 8, -1
    UNION ALL SELECT 2, 9, 9, -1 UNION ALL SELECT 2, 10, 10, -1 UNION ALL SELECT 2, 11, 11, -1
    UNION ALL SELECT 3, 0, 0, -1 UNION ALL SELECT 3, 1, 1, -1 UNION ALL SELECT 3, 2, 2, -1
    UNION ALL SELECT 3, 3, 3, -1 UNION ALL SELECT 3, 4, 4, -1 UNION ALL SELECT 3, 5, 5, -1
    UNION ALL SELECT 3, 6, 6, -1
    UNION ALL SELECT 4, 0, 0, -1 UNION ALL SELECT 4, 1, 1, -1 UNION ALL SELECT 4, 2, 2, -1
    UNION ALL SELECT 4, 3, 3, -1
    UNION ALL SELECT 5, 0, 0, -1 UNION ALL SELECT 5, 1, 1, -1 UNION ALL SELECT 5, 2, 2, -1
    UNION ALL SELECT 5, 3, 3, -1 UNION ALL SELECT 5, 5, 5, -1 UNION ALL SELECT 5, 7, 7, -1
    UNION ALL SELECT 5, 8, 8, -1
    UNION ALL SELECT 6, 0, 0, -1 UNION ALL SELECT 6, 1, 1, -1 UNION ALL SELECT 6, 2, 2, -1
    UNION ALL SELECT 6, 3, 3, -1 UNION ALL SELECT 6, 4, 4, -1 UNION ALL SELECT 6, 5, 5, -1
    UNION ALL SELECT 6, 6, 6, -1 UNION ALL SELECT 6, 7, 7, -1 UNION ALL SELECT 6, 8, 8, -1
    UNION ALL SELECT 6, 9, 9, -1 UNION ALL SELECT 6, 10, 10, -1 UNION ALL SELECT 6, 11, 11, -1
    UNION ALL SELECT 6, 12, 12, -1
    UNION ALL SELECT 7, 0, 0, -1 UNION ALL SELECT 7, 1, 1, -1 UNION ALL SELECT 7, 2, 2, -1
    UNION ALL SELECT 7, 3, 3, -1 UNION ALL SELECT 7, 4, 4, -1 UNION ALL SELECT 7, 5, 5, -1
    UNION ALL SELECT 7, 6, 6, -1 UNION ALL SELECT 7, 7, 7, -1
    UNION ALL SELECT 8, 0, 0, -1 UNION ALL SELECT 8, 1, 1, -1 UNION ALL SELECT 8, 2, 2, -1
    UNION ALL SELECT 8, 3, 3, -1 UNION ALL SELECT 8, 4, 4, -1 UNION ALL SELECT 8, 5, 5, -1
    UNION ALL SELECT 8, 6, 6, -1 UNION ALL SELECT 8, 7, 7, -1 UNION ALL SELECT 8, 8, 8, -1
    UNION ALL SELECT 8, 9, 9, -1 UNION ALL SELECT 8, 10, 10, -1 UNION ALL SELECT 8, 11, 11, -1
    UNION ALL SELECT 8, 12, 12, -1 UNION ALL SELECT 8, 13, 13, -1 UNION ALL SELECT 8, 14, 14, -1
    UNION ALL SELECT 8, 15, 15, -1 UNION ALL SELECT 8, 16, 16, -1 UNION ALL SELECT 8, 17, 17, -1
    UNION ALL SELECT 9, 0, 0, -1 UNION ALL SELECT 9, 1, 1, -1 UNION ALL SELECT 9, 2, 2, -1
    UNION ALL SELECT 9, 3, 3, -1 UNION ALL SELECT 9, 4, 4, -1 UNION ALL SELECT 9, 5, 5, -1
    UNION ALL SELECT 9, 6, 6, -1 UNION ALL SELECT 9, 7, 7, -1 UNION ALL SELECT 9, 8, 8, -1
    UNION ALL SELECT 9, 9, 9, -1 UNION ALL SELECT 9, 10, 10, -1 UNION ALL SELECT 9, 11, 11, -1
    UNION ALL SELECT 10, 1, 1, -1 UNION ALL SELECT 10, 2, 2, -1 UNION ALL SELECT 10, 3, 3, -1
    UNION ALL SELECT 10, 4, 4, -1
    UNION ALL SELECT 11, 0, 0, -1 UNION ALL SELECT 11, 1, 1, -1 UNION ALL SELECT 11, 2, 2, -1
    UNION ALL SELECT 11, 3, 3, -1 UNION ALL SELECT 11, 4, 4, -1 UNION ALL SELECT 11, 5, 5, -1
    UNION ALL SELECT 11, 6, 6, -1 UNION ALL SELECT 11, 7, 7, -1 UNION ALL SELECT 11, 8, 8, -1
    UNION ALL SELECT 11, 9, 9, -1 UNION ALL SELECT 11, 10, 10, -1 UNION ALL SELECT 11, 11, 11, -1
    UNION ALL SELECT 11, 12, 12, -1 UNION ALL SELECT 11, 13, 13, -1 UNION ALL SELECT 11, 14, 14, -1
    UNION ALL SELECT 11, 15, 15, -1 UNION ALL SELECT 11, 16, 16, -1 UNION ALL SELECT 11, 17, 17, -1
    UNION ALL SELECT 11, 18, 18, -1
    UNION ALL SELECT 12, 0, 0, -1 UNION ALL SELECT 12, 1, 1, -1 UNION ALL SELECT 12, 2, 2, -1
    UNION ALL SELECT 12, 3, 3, -1 UNION ALL SELECT 12, 4, 4, -1 UNION ALL SELECT 12, 5, 5, -1
    UNION ALL SELECT 12, 6, 6, -1 UNION ALL SELECT 12, 7, 7, -1 UNION ALL SELECT 12, 8, 8, -1
    UNION ALL SELECT 12, 9, 9, -1 UNION ALL SELECT 12, 10, 10, -1
    UNION ALL SELECT 14, 0, 0, -1 UNION ALL SELECT 14, 1, 1, -1 UNION ALL SELECT 14, 2, 2, -1
    UNION ALL SELECT 14, 3, 3, -1 UNION ALL SELECT 14, 4, 4, -1 UNION ALL SELECT 14, 5, 5, -1
    UNION ALL SELECT 14, 6, 6, -1 UNION ALL SELECT 14, 7, 7, -1 UNION ALL SELECT 14, 8, 8, -1
    UNION ALL SELECT 14, 9, 9, -1 UNION ALL SELECT 14, 10, 10, -1 UNION ALL SELECT 14, 11, 11, -1
    UNION ALL SELECT 14, 12, 12, -1 UNION ALL SELECT 14, 13, 13, -1 UNION ALL SELECT 14, 14, 14, -1
    UNION ALL SELECT 15, 2, 1, 15 UNION ALL SELECT 15, 3, 2, 15 UNION ALL SELECT 15, 4, 3, 15
    UNION ALL SELECT 15, 5, 4, 15 UNION ALL SELECT 15, 6, 1, 13 UNION ALL SELECT 15, 7, 2, 13
    UNION ALL SELECT 15, 8, 3, 13 UNION ALL SELECT 15, 9, 4, 13 UNION ALL SELECT 15, 10, 1, 14
    UNION ALL SELECT 15, 11, 2, 14 UNION ALL SELECT 15, 12, 3, 14 UNION ALL SELECT 15, 13, 4, 14
    UNION ALL SELECT 15, 14, 1, 3 UNION ALL SELECT 15, 15, 2, 3 UNION ALL SELECT 15, 16, 3, 3
    UNION ALL SELECT 15, 17, 4, 3 UNION ALL SELECT 15, 18, 1, 4 UNION ALL SELECT 15, 19, 2, 4
    UNION ALL SELECT 15, 20, 3, 4 UNION ALL SELECT 15, 21, 4, 4 UNION ALL SELECT 15, 22, 1, 17
    UNION ALL SELECT 15, 23, 2, 17 UNION ALL SELECT 15, 24, 3, 17 UNION ALL SELECT 15, 25, 4, 17
    UNION ALL SELECT 15, 26, 1, 10 UNION ALL SELECT 15, 27, 2, 10 UNION ALL SELECT 15, 28, 3, 10
    UNION ALL SELECT 15, 29, 4, 10 UNION ALL SELECT 15, 30, 1, 18 UNION ALL SELECT 15, 31, 2, 18
    UNION ALL SELECT 15, 32, 3, 18 UNION ALL SELECT 15, 33, 4, 18 UNION ALL SELECT 15, 34, 1, 1
    UNION ALL SELECT 15, 35, 2, 1 UNION ALL SELECT 15, 36, 3, 1 UNION ALL SELECT 15, 37, 4, 1
    UNION ALL SELECT 15, 38, 1, 2 UNION ALL SELECT 15, 39, 2, 2 UNION ALL SELECT 15, 40, 3, 2
    UNION ALL SELECT 15, 41, 4, 2 UNION ALL SELECT 15, 42, 1, 7 UNION ALL SELECT 15, 43, 2, 7
    UNION ALL SELECT 15, 44, 3, 7 UNION ALL SELECT 15, 45, 4, 7 UNION ALL SELECT 15, 46, 1, 5
    UNION ALL SELECT 15, 47, 2, 5 UNION ALL SELECT 15, 48, 3, 5 UNION ALL SELECT 15, 49, 4, 5
    UNION ALL SELECT 15, 61, 1, 11 UNION ALL SELECT 15, 62, 2, 11 UNION ALL SELECT 15, 63, 3, 11
    UNION ALL SELECT 15, 64, 4, 11 UNION ALL SELECT 15, 65, 1, 6 UNION ALL SELECT 15, 66, 2, 6
    UNION ALL SELECT 15, 67, 3, 6 UNION ALL SELECT 15, 68, 4, 6 UNION ALL SELECT 15, 69, 1, 12
    UNION ALL SELECT 15, 70, 2, 12 UNION ALL SELECT 15, 71, 3, 12 UNION ALL SELECT 15, 72, 4, 12
    UNION ALL SELECT 15, 73, 1, 16 UNION ALL SELECT 15, 74, 2, 16 UNION ALL SELECT 15, 75, 3, 16
    UNION ALL SELECT 15, 76, 4, 16 UNION ALL SELECT 15, 77, 1, 8 UNION ALL SELECT 15, 78, 2, 8
    UNION ALL SELECT 15, 79, 3, 8 UNION ALL SELECT 15, 80, 4, 8 UNION ALL SELECT 15, 86, 1, 9
    UNION ALL SELECT 15, 87, 2, 9 UNION ALL SELECT 15, 88, 3, 9 UNION ALL SELECT 15, 89, 4, 9
    UNION ALL SELECT 16, 1, 1, -1 UNION ALL SELECT 16, 2, 2, -1 UNION ALL SELECT 16, 3, 3, -1
    UNION ALL SELECT 16, 4, 4, -1 UNION ALL SELECT 16, 5, 5, -1 UNION ALL SELECT 16, 6, 6, -1
    UNION ALL SELECT 16, 7, 7, -1 UNION ALL SELECT 16, 8, 8, -1 UNION ALL SELECT 16, 9, 9, -1
    UNION ALL SELECT 16, 10, 10, -1
    UNION ALL SELECT 17, 1, 1, -1 UNION ALL SELECT 17, 2, 2, -1 UNION ALL SELECT 17, 3, 3, -1
    UNION ALL SELECT 17, 4, 4, -1
    UNION ALL SELECT 23, 0, 0, -1
    UNION ALL SELECT 24, 1, 1, -1 UNION ALL SELECT 24, 2, 2, -1 UNION ALL SELECT 24, 3, 3, -1
    UNION ALL SELECT 24, 4, 4, -1 UNION ALL SELECT 24, 5, 5, -1 UNION ALL SELECT 24, 6, 6, -1
    UNION ALL SELECT 24, 7, 7, -1 UNION ALL SELECT 24, 8, 8, -1 UNION ALL SELECT 24, 9, 9, -1
    UNION ALL SELECT 24, 10, 10, -1 UNION ALL SELECT 24, 11, 11, -1 UNION ALL SELECT 24, 12, 12, -1
    UNION ALL SELECT 24, 13, 13, -1 UNION ALL SELECT 24, 14, 14, -1 UNION ALL SELECT 24, 15, 15, -1
    UNION ALL SELECT 24, 16, 16, -1 UNION ALL SELECT 24, 17, 17, -1 UNION ALL SELECT 24, 18, 18, -1
    UNION ALL SELECT 24, 19, 19, -1
    UNION ALL SELECT 25, 1, 1, -1 UNION ALL SELECT 25, 2, 2, -1 UNION ALL SELECT 25, 3, 3, -1
    UNION ALL SELECT 25, 4, 4, -1 UNION ALL SELECT 25, 5, 5, -1 UNION ALL SELECT 25, 6, 6, -1
    UNION ALL SELECT 25, 7, 7, -1 UNION ALL SELECT 25, 8, 8, -1 UNION ALL SELECT 25, 9, 9, -1
    UNION ALL SELECT 25, 10, 10, -1 UNION ALL SELECT 25, 11, 11, -1 UNION ALL SELECT 25, 12, 12, -1
    UNION ALL SELECT 25, 13, 13, -1 UNION ALL SELECT 25, 14, 14, -1 UNION ALL SELECT 25, 15, 15, -1
    UNION ALL SELECT 25, 16, 16, -1 UNION ALL SELECT 25, 17, 17, -1 UNION ALL SELECT 25, 18, 18, -1
    UNION ALL SELECT 25, 19, 19, -1
    UNION ALL SELECT 26, 1, 2, 3 UNION ALL SELECT 26, 6, 3, 6 UNION ALL SELECT 26, 7, 4, 14
    UNION ALL SELECT 26, 28, 5, 15 UNION ALL SELECT 26, 29, 6, 7 UNION ALL SELECT 26, 30, 7, 18
    UNION ALL SELECT 28, 1, 1, -1 UNION ALL SELECT 28, 2, 2, -1 UNION ALL SELECT 28, 3, 3, -1
    UNION ALL SELECT 28, 4, 4, -1 UNION ALL SELECT 28, 5, 5, -1 UNION ALL SELECT 28, 6, 6, -1
    UNION ALL SELECT 28, 7, 7, -1 UNION ALL SELECT 28, 8, 8, -1 UNION ALL SELECT 28, 9, 9, -1
    UNION ALL SELECT 28, 10, 10, -1 UNION ALL SELECT 28, 11, 11, -1 UNION ALL SELECT 28, 12, 12, -1
    UNION ALL SELECT 28, 13, 13, -1 UNION ALL SELECT 28, 14, 14, -1 UNION ALL SELECT 28, 15, 15, -1
    UNION ALL SELECT 28, 16, 16, -1 UNION ALL SELECT 28, 17, 17, -1 UNION ALL SELECT 28, 18, 18, -1
    UNION ALL SELECT 28, 19, 19, -1 UNION ALL SELECT 28, 20, 20, -1
    UNION ALL SELECT 29, 1, 1, -1 UNION ALL SELECT 29, 2, 2, -1 UNION ALL SELECT 29, 3, 3, -1
    UNION ALL SELECT 29, 4, 4, -1 UNION ALL SELECT 29, 5, 5, -1 UNION ALL SELECT 29, 6, 6, -1
    UNION ALL SELECT 29, 7, 7, -1 UNION ALL SELECT 29, 8, 8, -1 UNION ALL SELECT 29, 9, 9, -1
    UNION ALL SELECT 29, 10, 10, -1 UNION ALL SELECT 29, 11, 11, -1 UNION ALL SELECT 29, 12, 12, -1
    UNION ALL SELECT 29, 13, 13, -1 UNION ALL SELECT 29, 14, 14, -1 UNION ALL SELECT 29, 15, 15, -1
    UNION ALL SELECT 29, 16, 16, -1 UNION ALL SELECT 29, 17, 17, -1 UNION ALL SELECT 29, 18, 18, -1
    UNION ALL SELECT 29, 19, 19, -1 UNION ALL SELECT 29, 20, 20, -1
    UNION ALL SELECT 30, 1, 1, -1 UNION ALL SELECT 30, 2, 2, -1 UNION ALL SELECT 30, 3, 3, -1
    UNION ALL SELECT 30, 4, 4, -1 UNION ALL SELECT 30, 5, 5, -1 UNION ALL SELECT 30, 6, 6, -1
    UNION ALL SELECT 30, 7, 7, -1 UNION ALL SELECT 30, 8, 8, -1 UNION ALL SELECT 30, 9, 9, -1
    UNION ALL SELECT 30, 10, 10, -1 UNION ALL SELECT 30, 11, 11, -1 UNION ALL SELECT 30, 12, 12, -1
    UNION ALL SELECT 30, 13, 13, -1 UNION ALL SELECT 30, 14, 14, -1 UNION ALL SELECT 30, 15, 15, -1
    UNION ALL SELECT 30, 16, 16, -1 UNION ALL SELECT 30, 17, 17, -1 UNION ALL SELECT 30, 18, 18, -1
    UNION ALL SELECT 30, 19, 19, -1 UNION ALL SELECT 30, 20, 20, -1
    UNION ALL SELECT 31, 1, 1, -1 UNION ALL SELECT 31, 2, 2, -1 UNION ALL SELECT 31, 3, 3, -1
    UNION ALL SELECT 31, 4, 4, -1 UNION ALL SELECT 31, 5, 5, -1 UNION ALL SELECT 31, 6, 6, -1
    UNION ALL SELECT 31, 7, 7, -1 UNION ALL SELECT 31, 8, 8, -1 UNION ALL SELECT 31, 9, 9, -1
    UNION ALL SELECT 33, 1, 1, -1 UNION ALL SELECT 33, 2, 1, -1 UNION ALL SELECT 33, 3, 1, -1
    UNION ALL SELECT 33, 4, 1, -1 UNION ALL SELECT 33, 5, 1, -1 UNION ALL SELECT 33, 6, 1, -1
    UNION ALL SELECT 33, 7, 1, -1 UNION ALL SELECT 33, 8, 1, -1 UNION ALL SELECT 33, 9, 1, -1
    UNION ALL SELECT 33, 10, 1, -1 UNION ALL SELECT 33, 11, 1, -1 UNION ALL SELECT 33, 12, 1, -1
    UNION ALL SELECT 33, 13, 1, -1 UNION ALL SELECT 33, 14, 1, -1 UNION ALL SELECT 33, 15, 1, -1
    UNION ALL SELECT 33, 16, 1, -1 UNION ALL SELECT 33, 17, 1, -1 UNION ALL SELECT 33, 18, 1, -1
    UNION ALL SELECT 33, 19, 1, -1 UNION ALL SELECT 33, 20, 1, -1
    UNION ALL SELECT 34, 1, 1, -1 UNION ALL SELECT 34, 2, 2, -1 UNION ALL SELECT 34, 3, 3, -1
    UNION ALL SELECT 34, 4, 4, -1 UNION ALL SELECT 34, 5, 5, -1 UNION ALL SELECT 34, 6, 6, -1
    UNION ALL SELECT 34, 7, 7, -1 UNION ALL SELECT 34, 8, 8, -1 UNION ALL SELECT 34, 9, 9, -1
    UNION ALL SELECT 34, 10, 10, -1 UNION ALL SELECT 34, 11, 11, -1 UNION ALL SELECT 34, 12, 12, -1
    UNION ALL SELECT 34, 13, 13, -1 UNION ALL SELECT 34, 14, 14, -1 UNION ALL SELECT 34, 15, 15, -1
    UNION ALL SELECT 34, 16, 16, -1 UNION ALL SELECT 34, 17, 17, -1 UNION ALL SELECT 34, 18, 18, -1
    UNION ALL SELECT 34, 19, 19, -1
    UNION ALL SELECT 35, 2, 2, -1 UNION ALL SELECT 35, 4, 4, -1 UNION ALL SELECT 35, 5, 5, -1
    UNION ALL SELECT 35, 6, 6, -1 UNION ALL SELECT 35, 7, 7, -1 UNION ALL SELECT 35, 8, 8, -1
    UNION ALL SELECT 35, 9, 9, -1 UNION ALL SELECT 35, 10, 10, -1 UNION ALL SELECT 35, 11, 11, -1
    UNION ALL SELECT 35, 12, 12, -1 UNION ALL SELECT 35, 13, 13, -1 UNION ALL SELECT 35, 14, 14, -1
    UNION ALL SELECT 35, 15, 15, -1 UNION ALL SELECT 35, 16, 16, -1 UNION ALL SELECT 35, 17, 17, -1
    UNION ALL SELECT 35, 18, 18, -1 UNION ALL SELECT 35, 19, 19, -1 UNION ALL SELECT 35, 28, 28, -1
    UNION ALL SELECT 35, 29, 29, -1 UNION ALL SELECT 35, 31, 31, -1 UNION ALL SELECT 35, 32, 32, -1
) AS `seed`
WHERE NOT EXISTS (SELECT 1 FROM `pet_breeds`);

-- What each pet type says when told to speak, and on its own. Types follow the client's
-- pet.configuration; the monsterplant (16) has nothing to say.
INSERT INTO `pet_speech` (`type_id`, `line`, `created_at`)
SELECT `seed`.*, CURRENT_TIMESTAMP FROM (
    SELECT 0 AS `type_id`, 'Woof!' AS `line`
    UNION ALL SELECT 0, 'Arf!' UNION ALL SELECT 0, 'Ruff ruff!' UNION ALL SELECT 0, '*wags tail*'
    UNION ALL SELECT 1, 'Meow!' UNION ALL SELECT 1, 'Purrr...' UNION ALL SELECT 1, 'Mew?'
    UNION ALL SELECT 1, '*stretches*'
    UNION ALL SELECT 2, 'Snap!' UNION ALL SELECT 2, 'Hsss...' UNION ALL SELECT 2, '*grins*'
    UNION ALL SELECT 3, 'Yap!' UNION ALL SELECT 3, 'Arf arf!' UNION ALL SELECT 3, 'Grrr...'
    UNION ALL SELECT 4, 'Grrr!' UNION ALL SELECT 4, 'Rawr!' UNION ALL SELECT 4, '*sniffs the air*'
    UNION ALL SELECT 5, 'Oink!' UNION ALL SELECT 5, 'Oink oink!' UNION ALL SELECT 5, '*snorts*'
    UNION ALL SELECT 6, 'Roar!' UNION ALL SELECT 6, 'Rrrawr!' UNION ALL SELECT 6, '*yawns*'
    UNION ALL SELECT 7, 'Hrumph!' UNION ALL SELECT 7, '*snorts*' UNION ALL SELECT 7, '*stomps*'
    UNION ALL SELECT 8, 'Hsss...' UNION ALL SELECT 8, '*clicks*' UNION ALL SELECT 8, '*spins a web*'
    UNION ALL SELECT 9, '...' UNION ALL SELECT 9, '*yawns*' UNION ALL SELECT 9, '*peeks out of its shell*'
    UNION ALL SELECT 10, 'Cluck!' UNION ALL SELECT 10, 'Bawk bawk!' UNION ALL SELECT 10, 'Cheep!'
    UNION ALL SELECT 11, 'Ribbit!' UNION ALL SELECT 11, 'Croak!' UNION ALL SELECT 11, '*blinks*'
    UNION ALL SELECT 12, 'Rawr!' UNION ALL SELECT 12, 'Grrrr!' UNION ALL SELECT 12, '*puffs smoke*'
    UNION ALL SELECT 13, 'Grrr!' UNION ALL SELECT 13, 'Rawr!'
    UNION ALL SELECT 14, 'Ooh ooh aah aah!' UNION ALL SELECT 14, 'Eek!' UNION ALL SELECT 14, '*scratches head*'
    UNION ALL SELECT 15, 'Neigh!' UNION ALL SELECT 15, '*snorts*' UNION ALL SELECT 15, '*stomps*'
    UNION ALL SELECT 17, 'Squeak!' UNION ALL SELECT 17, '*twitches nose*' UNION ALL SELECT 17, '*hops*'
    UNION ALL SELECT 18, 'Hehehe...' UNION ALL SELECT 18, '*glares*' UNION ALL SELECT 18, '*twitches nose*'
    UNION ALL SELECT 19, 'Sigh...' UNION ALL SELECT 19, '...' UNION ALL SELECT 19, '*sniffs*'
    UNION ALL SELECT 20, '<3' UNION ALL SELECT 20, '*blows a kiss*' UNION ALL SELECT 20, '*hops*'
    UNION ALL SELECT 21, 'Coo!' UNION ALL SELECT 21, 'Coo coo!'
    UNION ALL SELECT 22, 'Coo...' UNION ALL SELECT 22, '*glares*'
    UNION ALL SELECT 23, 'Hehehe...' UNION ALL SELECT 23, 'Eek!'
    UNION ALL SELECT 24, 'Grr!' UNION ALL SELECT 24, '*yawns*'
    UNION ALL SELECT 25, 'Yip!' UNION ALL SELECT 25, 'Arf!'
    UNION ALL SELECT 26, 'Hello there!' UNION ALL SELECT 26, 'Hmph!' UNION ALL SELECT 26, '*tips hat*'
    UNION ALL SELECT 27, 'Top o'' the mornin''!' UNION ALL SELECT 27, '*jingles coins*'
    UNION ALL SELECT 28, 'Mew!' UNION ALL SELECT 28, 'Mew mew!' UNION ALL SELECT 28, '*purrs*'
    UNION ALL SELECT 29, 'Yip!' UNION ALL SELECT 29, 'Arf!' UNION ALL SELECT 29, '*wags tail*'
    UNION ALL SELECT 30, 'Oink!' UNION ALL SELECT 30, '*squeals*'
    UNION ALL SELECT 31, 'Haloo!' UNION ALL SELECT 31, '*hums*'
    UNION ALL SELECT 32, 'Hehe!' UNION ALL SELECT 32, '*juggles*'
    UNION ALL SELECT 33, 'Screech!' UNION ALL SELECT 33, 'Skraa!'
    UNION ALL SELECT 34, 'Skreee!' UNION ALL SELECT 34, 'Rawr!' UNION ALL SELECT 34, '*clicks claws*'
    UNION ALL SELECT 35, 'Moo!' UNION ALL SELECT 35, 'Mooo!' UNION ALL SELECT 35, '*chews*'
    UNION ALL SELECT 36, 'Woof!' UNION ALL SELECT 36, 'Rawr!' UNION ALL SELECT 36, '*puffs smoke*'
) AS `seed`
WHERE NOT EXISTS (SELECT 1 FROM `pet_speech`);

-- The group badge editor's parts, without which no group can be made: the frames of the client's
-- group_badge bundle. file_name is tinted with the layer's colour, mask_file_name laid over it as it is.
-- Never point a part_id at another picture: every badge saved with it would change. New parts go on the
-- end. part_type 0 is a base, 1 a symbol.
INSERT INTO `guild_badge_parts` (`part_type`, `part_id`, `file_name`, `mask_file_name`, `created_at`)
SELECT `seed`.*, CURRENT_TIMESTAMP FROM (
    SELECT 0 AS `part_type`, 1 AS `part_id`, 'base_advanced_1' AS `file_name`, '' AS `mask_file_name`
    UNION ALL SELECT 0, 2, 'base_advanced_2', ''
    UNION ALL SELECT 0, 3, 'base_advanced_3', ''
    UNION ALL SELECT 0, 4, 'base_advanced_4', ''
    UNION ALL SELECT 0, 5, 'base_basic_1', ''
    UNION ALL SELECT 0, 6, 'base_basic_2', ''
    UNION ALL SELECT 0, 7, 'base_basic_3', ''
    UNION ALL SELECT 0, 8, 'base_basic_4', ''
    UNION ALL SELECT 0, 9, 'base_basic_5', ''
    UNION ALL SELECT 0, 10, 'base_beams_part1', 'base_beams_part2'
    UNION ALL SELECT 0, 11, 'base_book', ''
    UNION ALL SELECT 0, 12, 'base_circles_1', ''
    UNION ALL SELECT 0, 13, 'base_circles_2', ''
    UNION ALL SELECT 0, 14, 'base_egg', ''
    UNION ALL SELECT 0, 15, 'base_gold_1_part1', 'base_gold_1_part2'
    UNION ALL SELECT 0, 16, 'base_gold_2_part1', 'base_gold_2_part2'
    UNION ALL SELECT 0, 17, 'base_gradient_1', ''
    UNION ALL SELECT 0, 18, 'base_gradient_2', ''
    UNION ALL SELECT 0, 19, 'base_misc_1_part1', 'base_misc_1_part2'
    UNION ALL SELECT 0, 20, 'base_misc_2', ''
    UNION ALL SELECT 0, 21, 'base_ornament', ''
    UNION ALL SELECT 0, 22, 'base_ornament_1_part1', 'base_ornament_1_part2'
    UNION ALL SELECT 0, 23, 'base_ornament_2_part1', 'base_ornament_2_part2'
    UNION ALL SELECT 0, 24, 'base_pin_part1', 'base_pin_part2'
    UNION ALL SELECT 0, 25, 'base_ring', ''
    UNION ALL SELECT 0, 26, 'base_shield_part1', 'base_shield_part2'
    UNION ALL SELECT 0, 27, 'base_simplestar_part1', 'base_simplestar_part2'
    UNION ALL SELECT 0, 28, 'base_spiral', ''
    UNION ALL SELECT 0, 29, 'base_transparent', ''
    UNION ALL SELECT 1, 1, 'symbol_0', ''
    UNION ALL SELECT 1, 2, 'symbol_1', ''
    UNION ALL SELECT 1, 3, 'symbol_2', ''
    UNION ALL SELECT 1, 4, 'symbol_3', ''
    UNION ALL SELECT 1, 5, 'symbol_4', ''
    UNION ALL SELECT 1, 6, 'symbol_5', ''
    UNION ALL SELECT 1, 7, 'symbol_6', ''
    UNION ALL SELECT 1, 8, 'symbol_7', ''
    UNION ALL SELECT 1, 9, 'symbol_8', ''
    UNION ALL SELECT 1, 10, 'symbol_9', ''
    UNION ALL SELECT 1, 11, 'symbol_a', ''
    UNION ALL SELECT 1, 12, 'symbol_alligator', ''
    UNION ALL SELECT 1, 13, 'symbol_americanfootball_part1', 'symbol_americanfootball_part2'
    UNION ALL SELECT 1, 14, 'symbol_arrow_down', ''
    UNION ALL SELECT 1, 15, 'symbol_arrow_left', ''
    UNION ALL SELECT 1, 16, 'symbol_arrow_right', ''
    UNION ALL SELECT 1, 17, 'symbol_arrow_up', ''
    UNION ALL SELECT 1, 18, 'symbol_arrowbig_up', ''
    UNION ALL SELECT 1, 19, 'symbol_award_part1', 'symbol_award_part2'
    UNION ALL SELECT 1, 20, 'symbol_axe_part1', 'symbol_axe_part2'
    UNION ALL SELECT 1, 21, 'symbol_b', ''
    UNION ALL SELECT 1, 22, 'symbol_background_1', ''
    UNION ALL SELECT 1, 23, 'symbol_background_2', ''
    UNION ALL SELECT 1, 24, 'symbol_background_3_part1', 'symbol_background_3_part2'
    UNION ALL SELECT 1, 25, 'symbol_ball_1_part1', 'symbol_ball_1_part2'
    UNION ALL SELECT 1, 26, 'symbol_ball_2_part1', 'symbol_ball_2_part2'
    UNION ALL SELECT 1, 27, 'symbol_bananapeel', ''
    UNION ALL SELECT 1, 28, 'symbol_battleball', ''
    UNION ALL SELECT 1, 29, 'symbol_biohazard', ''
    UNION ALL SELECT 1, 30, 'symbol_bird', ''
    UNION ALL SELECT 1, 31, 'symbol_bishop', ''
    UNION ALL SELECT 1, 32, 'symbol_bobba', ''
    UNION ALL SELECT 1, 33, 'symbol_bomb_part1', 'symbol_bomb_part2'
    UNION ALL SELECT 1, 34, 'symbol_bow', ''
    UNION ALL SELECT 1, 35, 'symbol_box_1', ''
    UNION ALL SELECT 1, 36, 'symbol_box_2', ''
    UNION ALL SELECT 1, 37, 'symbol_bug_part1', 'symbol_bug_part2'
    UNION ALL SELECT 1, 38, 'symbol_bunting_1', ''
    UNION ALL SELECT 1, 39, 'symbol_bunting_2', ''
    UNION ALL SELECT 1, 40, 'symbol_butterfly_part1', 'symbol_butterfly_part2'
    UNION ALL SELECT 1, 41, 'symbol_c', ''
    UNION ALL SELECT 1, 42, 'symbol_capsbig_part1', 'symbol_capsbig_part2'
    UNION ALL SELECT 1, 43, 'symbol_capssmall_part1', 'symbol_capssmall_part2'
    UNION ALL SELECT 1, 44, 'symbol_cloud', ''
    UNION ALL SELECT 1, 45, 'symbol_coalion', ''
    UNION ALL SELECT 1, 46, 'symbol_cocoamug', ''
    UNION ALL SELECT 1, 47, 'symbol_cowskull_part1', 'symbol_cowskull_part2'
    UNION ALL SELECT 1, 48, 'symbol_credit_part1', 'symbol_credit_part2'
    UNION ALL SELECT 1, 49, 'symbol_cross', ''
    UNION ALL SELECT 1, 50, 'symbol_crown_part1', 'symbol_crown_part2'
    UNION ALL SELECT 1, 51, 'symbol_d', ''
    UNION ALL SELECT 1, 52, 'symbol_dashflag', ''
    UNION ALL SELECT 1, 53, 'symbol_diamond', ''
    UNION ALL SELECT 1, 54, 'symbol_diamondring_part1', 'symbol_diamondring_part2'
    UNION ALL SELECT 1, 55, 'symbol_diamsmall', ''
    UNION ALL SELECT 1, 56, 'symbol_diamsmall2', ''
    UNION ALL SELECT 1, 57, 'symbol_diploma_part1', 'symbol_diploma_part2'
    UNION ALL SELECT 1, 58, 'symbol_discoball_part1', 'symbol_discoball_part2'
    UNION ALL SELECT 1, 59, 'symbol_dog', ''
    UNION ALL SELECT 1, 60, 'symbol_drop', ''
    UNION ALL SELECT 1, 61, 'symbol_e', ''
    UNION ALL SELECT 1, 62, 'symbol_electricguitarh_part1', 'symbol_electricguitarh_part2'
    UNION ALL SELECT 1, 63, 'symbol_electricguitarv_part1', 'symbol_electricguitarv_part2'
    UNION ALL SELECT 1, 64, 'symbol_eyeball_part1', 'symbol_eyeball_part2'
    UNION ALL SELECT 1, 65, 'symbol_f', ''
    UNION ALL SELECT 1, 66, 'symbol_film', ''
    UNION ALL SELECT 1, 67, 'symbol_fingersheavy', ''
    UNION ALL SELECT 1, 68, 'symbol_fingersv', ''
    UNION ALL SELECT 1, 69, 'symbol_fist', ''
    UNION ALL SELECT 1, 70, 'symbol_flame_1', ''
    UNION ALL SELECT 1, 71, 'symbol_flame_2', ''
    UNION ALL SELECT 1, 72, 'symbol_flame_part1', 'symbol_flame_part2'
    UNION ALL SELECT 1, 73, 'symbol_flash', ''
    UNION ALL SELECT 1, 74, 'symbol_flower_1_part1', 'symbol_flower_1_part2'
    UNION ALL SELECT 1, 75, 'symbol_flower_2', ''
    UNION ALL SELECT 1, 76, 'symbol_flower_3', ''
    UNION ALL SELECT 1, 77, 'symbol_flower_4', ''
    UNION ALL SELECT 1, 78, 'symbol_football', ''
    UNION ALL SELECT 1, 79, 'symbol_g', ''
    UNION ALL SELECT 1, 80, 'symbol_gamepad', ''
    UNION ALL SELECT 1, 81, 'symbol_gem1_part1', 'symbol_gem1_part2'
    UNION ALL SELECT 1, 82, 'symbol_gem2_part1', 'symbol_gem2_part2'
    UNION ALL SELECT 1, 83, 'symbol_gem3_part1', 'symbol_gem3_part2'
    UNION ALL SELECT 1, 84, 'symbol_gtr_part1', 'symbol_gtr_part2'
    UNION ALL SELECT 1, 85, 'symbol_h', ''
    UNION ALL SELECT 1, 86, 'symbol_hat', ''
    UNION ALL SELECT 1, 87, 'symbol_hawk', ''
    UNION ALL SELECT 1, 88, 'symbol_hc_part1', 'symbol_hc_part2'
    UNION ALL SELECT 1, 89, 'symbol_heart_1_part1', 'symbol_heart_1_part2'
    UNION ALL SELECT 1, 90, 'symbol_heart_2_part1', 'symbol_heart_2_part2'
    UNION ALL SELECT 1, 91, 'symbol_hearts_down', ''
    UNION ALL SELECT 1, 92, 'symbol_hearts_up', ''
    UNION ALL SELECT 1, 93, 'symbol_horseshoe', ''
    UNION ALL SELECT 1, 94, 'symbol_i', ''
    UNION ALL SELECT 1, 95, 'symbol_inksplatter', ''
    UNION ALL SELECT 1, 96, 'symbol_j', ''
    UNION ALL SELECT 1, 97, 'symbol_jingjang_part1', 'symbol_jingjang_part2'
    UNION ALL SELECT 1, 98, 'symbol_k', ''
    UNION ALL SELECT 1, 99, 'symbol_l', ''
    UNION ALL SELECT 1, 100, 'symbol_leaf', ''
    UNION ALL SELECT 1, 101, 'symbol_lips_part1', 'symbol_lips_part2'
    UNION ALL SELECT 1, 102, 'symbol_m', ''
    UNION ALL SELECT 1, 103, 'symbol_micstand', ''
    UNION ALL SELECT 1, 104, 'symbol_mirror_part1', 'symbol_mirror_part2'
    UNION ALL SELECT 1, 105, 'symbol_monkeywrench', ''
    UNION ALL SELECT 1, 106, 'symbol_n', ''
    UNION ALL SELECT 1, 107, 'symbol_note', ''
    UNION ALL SELECT 1, 108, 'symbol_note1', ''
    UNION ALL SELECT 1, 109, 'symbol_note2', ''
    UNION ALL SELECT 1, 110, 'symbol_note3', ''
    UNION ALL SELECT 1, 111, 'symbol_nursecross', ''
    UNION ALL SELECT 1, 112, 'symbol_o', ''
    UNION ALL SELECT 1, 113, 'symbol_omie', ''
    UNION ALL SELECT 1, 114, 'symbol_oval_part1', 'symbol_oval_part2'
    UNION ALL SELECT 1, 115, 'symbol_p', ''
    UNION ALL SELECT 1, 116, 'symbol_pawprint', ''
    UNION ALL SELECT 1, 117, 'symbol_peace', ''
    UNION ALL SELECT 1, 118, 'symbol_pencil_part1', 'symbol_pencil_part2'
    UNION ALL SELECT 1, 119, 'symbol_pixel_part1', 'symbol_pixel_part2'
    UNION ALL SELECT 1, 120, 'symbol_planet_part1', 'symbol_planet_part2'
    UNION ALL SELECT 1, 121, 'symbol_q', ''
    UNION ALL SELECT 1, 122, 'symbol_queen', ''
    UNION ALL SELECT 1, 123, 'symbol_r', ''
    UNION ALL SELECT 1, 124, 'symbol_rainbow_part1', 'symbol_rainbow_part2'
    UNION ALL SELECT 1, 125, 'symbol_rock', ''
    UNION ALL SELECT 1, 126, 'symbol_rook', ''
    UNION ALL SELECT 1, 127, 'symbol_rosete', ''
    UNION ALL SELECT 1, 128, 'symbol_s', ''
    UNION ALL SELECT 1, 129, 'symbol_screw', ''
    UNION ALL SELECT 1, 130, 'symbol_shape', ''
    UNION ALL SELECT 1, 131, 'symbol_skate', ''
    UNION ALL SELECT 1, 132, 'symbol_smallring_part1', 'symbol_smallring_part2'
    UNION ALL SELECT 1, 133, 'symbol_snowstorm_part1', 'symbol_snowstorm_part2'
    UNION ALL SELECT 1, 134, 'symbol_sphere', ''
    UNION ALL SELECT 1, 135, 'symbol_spraycan_part1', 'symbol_spraycan_part2'
    UNION ALL SELECT 1, 136, 'symbol_star_1', ''
    UNION ALL SELECT 1, 137, 'symbol_star_2', ''
    UNION ALL SELECT 1, 138, 'symbol_stars1', ''
    UNION ALL SELECT 1, 139, 'symbol_stars2', ''
    UNION ALL SELECT 1, 140, 'symbol_stars3', ''
    UNION ALL SELECT 1, 141, 'symbol_stars4', ''
    UNION ALL SELECT 1, 142, 'symbol_stars5', ''
    UNION ALL SELECT 1, 143, 'symbol_stickL_part1', 'symbol_stickL_part2'
    UNION ALL SELECT 1, 144, 'symbol_stickR_part1', 'symbol_stickR_part2'
    UNION ALL SELECT 1, 145, 'symbol_sword_1_part1', 'symbol_sword_1_part2'
    UNION ALL SELECT 1, 146, 'symbol_sword_2_part1', 'symbol_sword_2_part2'
    UNION ALL SELECT 1, 147, 'symbol_sword_3_part1', 'symbol_sword_3_part2'
    UNION ALL SELECT 1, 148, 'symbol_t', ''
    UNION ALL SELECT 1, 149, 'symbol_u', ''
    UNION ALL SELECT 1, 150, 'symbol_v', ''
    UNION ALL SELECT 1, 151, 'symbol_vip_part1', 'symbol_vip_part2'
    UNION ALL SELECT 1, 152, 'symbol_w', ''
    UNION ALL SELECT 1, 153, 'symbol_waterdrop_part1', 'symbol_waterdrop_part2'
    UNION ALL SELECT 1, 154, 'symbol_wings_1', ''
    UNION ALL SELECT 1, 155, 'symbol_wings_2', ''
    UNION ALL SELECT 1, 156, 'symbol_wolverine', ''
    UNION ALL SELECT 1, 157, 'symbol_x', ''
    UNION ALL SELECT 1, 158, 'symbol_y', ''
    UNION ALL SELECT 1, 159, 'symbol_z', ''
) AS `seed`
WHERE NOT EXISTS (SELECT 1 FROM `guild_badge_parts`);

-- The group palettes: slot 0 the badge's, 1 the primary colour, 2 the secondary. Changing the colour
-- behind an id repaints every group using it.
INSERT INTO `guild_colors` (`slot`, `color_id`, `color`, `created_at`)
SELECT `seed`.*, CURRENT_TIMESTAMP FROM (
    SELECT 0 AS `slot`, 1 AS `color_id`, 'EEEEEE' AS `color`
    UNION ALL SELECT 0, 2, 'FFFFFF' UNION ALL SELECT 0, 3, 'BBBBBB' UNION ALL SELECT 0, 4, '888888'
    UNION ALL SELECT 0, 5, '555555' UNION ALL SELECT 0, 6, '222222' UNION ALL SELECT 0, 7, 'FFF6C8'
    UNION ALL SELECT 0, 8, 'FFE500' UNION ALL SELECT 0, 9, 'FFB100' UNION ALL SELECT 0, 10, 'FF7B00'
    UNION ALL SELECT 0, 11, 'FF3300' UNION ALL SELECT 0, 12, 'D30000' UNION ALL SELECT 0, 13, '9E0000'
    UNION ALL SELECT 0, 14, 'FFD3E2' UNION ALL SELECT 0, 15, 'FF80B2' UNION ALL SELECT 0, 16, 'FF2D7C'
    UNION ALL SELECT 0, 17, 'C4006A' UNION ALL SELECT 0, 18, '8B004B' UNION ALL SELECT 0, 19, 'E3D4FF'
    UNION ALL SELECT 0, 20, 'B37DFF' UNION ALL SELECT 0, 21, '8A2BE2' UNION ALL SELECT 0, 22, '5B00B5'
    UNION ALL SELECT 0, 23, '2E0066' UNION ALL SELECT 0, 24, 'CFE7FF' UNION ALL SELECT 0, 25, '6FB7FF'
    UNION ALL SELECT 0, 26, '1B7EE8' UNION ALL SELECT 0, 27, '0B4FA8' UNION ALL SELECT 0, 28, '032C66'
    UNION ALL SELECT 0, 29, 'D3FFE9' UNION ALL SELECT 0, 30, '6FE3A8' UNION ALL SELECT 0, 31, '1BB866'
    UNION ALL SELECT 0, 32, '0B7A42' UNION ALL SELECT 0, 33, '024023' UNION ALL SELECT 0, 34, 'FFE9C9'
    UNION ALL SELECT 0, 35, 'E0B37A' UNION ALL SELECT 0, 36, 'A87438' UNION ALL SELECT 0, 37, '6B4415'
    UNION ALL SELECT 0, 38, '3B2308'
    UNION ALL SELECT 1, 1, 'EEEEEE' UNION ALL SELECT 1, 2, 'BBBBBB' UNION ALL SELECT 1, 3, '888888'
    UNION ALL SELECT 1, 4, '555555' UNION ALL SELECT 1, 5, '222222' UNION ALL SELECT 1, 6, 'FFE500'
    UNION ALL SELECT 1, 7, 'FFB100' UNION ALL SELECT 1, 8, 'FF7B00' UNION ALL SELECT 1, 9, 'FF3300'
    UNION ALL SELECT 1, 10, 'D30000' UNION ALL SELECT 1, 11, '9E0000' UNION ALL SELECT 1, 12, 'FF80B2'
    UNION ALL SELECT 1, 13, 'FF2D7C' UNION ALL SELECT 1, 14, 'C4006A' UNION ALL SELECT 1, 15, 'B37DFF'
    UNION ALL SELECT 1, 16, '8A2BE2' UNION ALL SELECT 1, 17, '5B00B5' UNION ALL SELECT 1, 18, '6FB7FF'
    UNION ALL SELECT 1, 19, '1B7EE8' UNION ALL SELECT 1, 20, '0B4FA8' UNION ALL SELECT 1, 21, '6FE3A8'
    UNION ALL SELECT 1, 22, '1BB866' UNION ALL SELECT 1, 23, '0B7A42' UNION ALL SELECT 1, 24, 'E0B37A'
    UNION ALL SELECT 1, 25, 'A87438' UNION ALL SELECT 1, 26, '6B4415'
    UNION ALL SELECT 2, 1, 'EEEEEE' UNION ALL SELECT 2, 2, 'BBBBBB' UNION ALL SELECT 2, 3, '888888'
    UNION ALL SELECT 2, 4, '555555' UNION ALL SELECT 2, 5, '222222' UNION ALL SELECT 2, 6, 'FFE500'
    UNION ALL SELECT 2, 7, 'FFB100' UNION ALL SELECT 2, 8, 'FF7B00' UNION ALL SELECT 2, 9, 'FF3300'
    UNION ALL SELECT 2, 10, 'D30000' UNION ALL SELECT 2, 11, '9E0000' UNION ALL SELECT 2, 12, 'FF80B2'
    UNION ALL SELECT 2, 13, 'FF2D7C' UNION ALL SELECT 2, 14, 'C4006A' UNION ALL SELECT 2, 15, 'B37DFF'
    UNION ALL SELECT 2, 16, '8A2BE2' UNION ALL SELECT 2, 17, '5B00B5' UNION ALL SELECT 2, 18, '6FB7FF'
    UNION ALL SELECT 2, 19, '1B7EE8' UNION ALL SELECT 2, 20, '0B4FA8' UNION ALL SELECT 2, 21, '6FE3A8'
    UNION ALL SELECT 2, 22, '1BB866' UNION ALL SELECT 2, 23, '0B7A42' UNION ALL SELECT 2, 24, 'E0B37A'
    UNION ALL SELECT 2, 25, 'A87438' UNION ALL SELECT 2, 26, '6B4415'
) AS `seed`
WHERE NOT EXISTS (SELECT 1 FROM `guild_colors`);

-- The call for help topics, with the names, order and consequences Habbo sends (six official
-- CfhTopicsInit captures, 2026-10-12). The ids are the client's help.cfh.topic.<id> texts, the
-- categories its help.cfh.reason.<name> texts.
INSERT INTO `cfh_topics` (`id`, `category`, `name`, `consequence`, `sort_order`, `enabled`)
SELECT `seed`.*, 1 FROM (
    SELECT 1 AS `id`, 'sexual_content' AS `category`, 'explicit_sexual_talk' AS `name`,
        'auto_reply' AS `consequence`, 100 AS `sort_order`
    UNION ALL SELECT 2, 'sexual_content', 'cybersex', 'auto_reply', 101
    UNION ALL SELECT 3, 'sexual_content', 'sexual_webcam_images', 'auto_reply', 102
    UNION ALL SELECT 36, 'sexual_content', 'sex_links', 'auto_reply', 103
    UNION ALL SELECT 39, 'sexual_content', 'sexual_abuse_and_exploitation_of_children_anonymous_report', 'auto_reply', 104
    UNION ALL SELECT 6, 'pii_meeting_irl', 'meet_irl', 'auto_reply', 200
    UNION ALL SELECT 8, 'pii_meeting_irl', 'asking_pii', 'auto_reply', 201
    UNION ALL SELECT 9, 'scamming', 'scamsites_promoting', 'auto_reply', 300
    UNION ALL SELECT 10, 'scamming', 'selling_buying_accounts_or_furni', 'auto_reply', 301
    UNION ALL SELECT 11, 'scamming', 'stealing_accounts_or_furni', 'auto_reply', 302
    UNION ALL SELECT 32, 'scamming', 'hacking_scamming_tricks', 'auto_reply', 303
    UNION ALL SELECT 33, 'scamming', 'fraud', 'auto_reply', 304
    UNION ALL SELECT 12, 'trolling_bad_behavior', 'bullying', 'auto_reply', 400
    UNION ALL SELECT 13, 'trolling_bad_behavior', 'habbo_name', 'auto_reply', 401
    UNION ALL SELECT 34, 'trolling_bad_behavior', 'inappropiate_room_group_event', 'auto_reply', 402
    UNION ALL SELECT 14, 'trolling_bad_behavior', 'swearing', 'auto_reply', 403
    UNION ALL SELECT 15, 'trolling_bad_behavior', 'drugs_promotion', 'auto_reply', 404
    UNION ALL SELECT 16, 'trolling_bad_behavior', 'gambling', 'auto_reply', 405
    UNION ALL SELECT 17, 'trolling_bad_behavior', 'staff_impersonation', 'auto_reply', 406
    UNION ALL SELECT 18, 'trolling_bad_behavior', 'minors_access', 'auto_reply', 407
    UNION ALL SELECT 19, 'violent_behavior', 'hate_speech', 'auto_reply', 500
    UNION ALL SELECT 20, 'violent_behavior', 'violent_roleplay', 'auto_reply', 501
    UNION ALL SELECT 21, 'violent_behavior', 'self_threatening', 'self_harm_notification', 502
    UNION ALL SELECT 22, 'game_interruption', 'flooding', 'auto_reply', 600
    UNION ALL SELECT 29, 'game_interruption', 'raids', 'auto_reply', 601
    UNION ALL SELECT 35, 'game_interruption', 'scripting', 'auto_reply', 602
    UNION ALL SELECT 40, 'unlawful_activity', 'unlawful_activity', 'auto_reply', 700
) AS `seed`
WHERE NOT EXISTS (SELECT 1 FROM `cfh_topics`);

-- The staff picks (kind 1) as a hidden category of the navigator's Public tab: Habbo shows none there.
INSERT INTO `navigator_public_categories` (
    `name`, `order_num`, `force_closed`, `view_mode`, `visible`, `kind`, `created_at`
)
SELECT '', 0, 0, 1, 0, 1, CURRENT_TIMESTAMP
FROM (SELECT 1) AS `seed`
WHERE NOT EXISTS (SELECT 1 FROM `navigator_public_categories`);

-- The client's addresses of the hotel's own gamedata files. Each follows its file (linked_file); the
-- value here is what is sent while Turbo:Gamedata:PublicUrl is empty.
INSERT INTO `gamedata_variables` (`variable_key`, `value`, `linked_file`, `created_at`)
SELECT `seed`.*, CURRENT_TIMESTAMP FROM (
    SELECT 'furnituredata.url' AS `variable_key`, '"/gamedata/furnidata_json/0"' AS `value`,
        'furnidata_json' AS `linked_file`
    UNION ALL SELECT 'productdata.url', '"/gamedata/productdata_json/0"', 'productdata_json'
    UNION ALL SELECT 'gamedata.urls.externalTexts', '"/gamedata/external_flash_texts/0"', 'external_flash_texts'
    UNION ALL SELECT 'figuredata.url', '"/gamedata/figuredata_json/0"', 'figuredata_json'
    UNION ALL SELECT 'figuremap.url', '"/gamedata/figuremap_json/0"', 'figuremap_json'
    UNION ALL SELECT 'effectmap.url', '"/gamedata/effectmap_json/0"', 'effectmap_json'
) AS `seed`
WHERE NOT EXISTS (SELECT 1 FROM `gamedata_variables`);

-- The three campaigns of Habbo's quest window (2026-10-09); the codes are the client's
-- quests.<campaign>.<code> texts. Inferred, not seen: the badges to wear, the end date, and the dot
-- quests' steps and rewards, whose types nothing counts yet. The campaigns are filled last.
INSERT INTO `quests` (
    `campaign_id`, `localization_code`, `type`, `target`, `total_steps`, `reward_amount`, `sort_order`,
    `chain_code`, `activity_point_type`, `image_version`, `catalog_page_name`, `easy`, `created_at`
)
SELECT `seed`.*, 0, '', '', 0, CURRENT_TIMESTAMP FROM (
    -- bawcollab_worlds
    SELECT 1 AS `campaign_id`, '1771579447385' AS `localization_code`, 'WEAR_BADGE' AS `type`,
        'W2601' AS `target`, 1 AS `total_steps`, 0 AS `reward_amount`, 0 AS `sort_order`,
        '1771579236591' AS `chain_code`
    UNION ALL SELECT 1, '1771579590928', 'WEAR_BADGE', 'W2610', 1, 0, 1, '1771579236591'
    UNION ALL SELECT 1, '1771579734993', 'WEAR_BADGE', 'W2609', 1, 0, 2, '1771579236591'
    UNION ALL SELECT 1, '1771579820366', 'WEAR_BADGE', 'W2604', 1, 0, 3, '1771579236591'
    UNION ALL SELECT 1, '1771579914271', 'WEAR_BADGE', 'W2603', 1, 0, 4, '1771579236591'
    UNION ALL SELECT 1, '1771580011052', 'WEAR_BADGE', 'W2602', 1, 0, 5, '1771579236591'
    UNION ALL SELECT 1, '1771580115098', 'WEAR_BADGE', 'W2605', 1, 0, 6, '1771579236591'
    UNION ALL SELECT 1, '1771580187651', 'WEAR_BADGE', 'W2606', 1, 0, 7, '1771579236591'
    UNION ALL SELECT 1, '1771580591567', 'WEAR_BADGE', 'W2608', 1, 0, 8, '1771579236591'
    UNION ALL SELECT 1, '1771580655461', 'WEAR_BADGE', 'W2607', 1, 0, 9, '1771579236591'
    -- bawcollab_dlc
    UNION ALL SELECT 2, '1771583870994', 'WEAR_BADGE', 'W26V2', 1, 0, 10, '1771583727360'
    UNION ALL SELECT 2, '1771584000727', 'WEAR_BADGE', 'W26V3', 1, 0, 11, '1771583727360'
    UNION ALL SELECT 2, '1771584285810', 'WEAR_BADGE', 'W26V1', 1, 0, 12, '1771583727360'
    -- connect_dots26
    UNION ALL SELECT 3, '1775040549468', 'CONNECT_DOTS_RED', '', 50, 50, 13, ''
    UNION ALL SELECT 3, '1775047542145', 'CONNECT_DOTS_YELLOW', '', 50, 50, 14, ''
    UNION ALL SELECT 3, '1775047630826', 'CONNECT_DOTS_BLUE', '', 50, 50, 15, ''
    UNION ALL SELECT 3, '1775047706464', 'CONNECT_DOTS_GREEN', '', 50, 50, 16, ''
    UNION ALL SELECT 3, '1775047779417', 'CONNECT_DOTS_SCORE_MOVE', '', 1, 50, 17, ''
    UNION ALL SELECT 3, '1775047832397', 'CONNECT_DOTS_ALL_MOVES', '', 1, 50, 18, ''
    UNION ALL SELECT 3, '1775052215082', 'CONNECT_DOTS_SCORE_MINUTE', '', 1, 50, 19, ''
) AS `seed`
WHERE NOT EXISTS (SELECT 1 FROM `quest_campaigns`);

-- The campaigns themselves.
INSERT INTO `quest_campaigns` (`id`, `code`, `sort_order`, `ends_at`, `enabled`, `created_at`)
SELECT `seed`.*, 1, CURRENT_TIMESTAMP FROM (
    SELECT 1 AS `id`, 'bawcollab_worlds' AS `code`, 1 AS `sort_order`, '2027-03-09 00:00:00' AS `ends_at`
    UNION ALL SELECT 2, 'bawcollab_dlc', 2, '2027-03-09 00:00:00'
    UNION ALL SELECT 3, 'connect_dots26', 3, NULL
) AS `seed`
WHERE NOT EXISTS (SELECT 1 FROM `quest_campaigns`);

-- Official daily tasks, by the client's dailytask.<code> texts. The first is on: visit ten rooms (its
-- reward is inferred). The other three are off and name no furni, as Habbo's hints do not say which:
-- "Ramped Up" a skate ramp, "I, Spider" a spider, "Rest Your Feet!" a bed.
INSERT INTO `daily_task_definitions` (
    `code`, `quest_type`, `required_repeats`, `enabled`, `reward_amount`, `target`, `image_version`,
    `catalog_name`, `is_bonus`, `reward_product_type`, `reward_type_id`, `created_at`
)
SELECT `seed`.*, '', '', '', 0, 8, '0', CURRENT_TIMESTAMP FROM (
    SELECT '1734011389107_G' AS `code`, 'explore' AS `quest_type`, 10 AS `required_repeats`,
        1 AS `enabled`, 10 AS `reward_amount`
    UNION ALL SELECT '1735033170628_G', 'find_furni', 1, 0, 10
    UNION ALL SELECT '1736419911400_G', 'find_furni', 1, 0, 20
    UNION ALL SELECT '1742379817871_G', 'find_furni', 1, 0, 10
) AS `seed`
WHERE NOT EXISTS (SELECT 1 FROM `daily_task_definitions`);

-- Bonus Bag III, the furni of the campaign below, for a hotel that has not taken its furniture in yet.
INSERT INTO `furniture_definitions` (
    `sprite_id`, `name`, `type`, `category`, `logic`, `total_states`, `width`, `length`, `stack_height`,
    `can_stack`, `can_walk`, `can_sit`, `can_lay`, `can_recycle`, `can_trade`, `can_group`, `can_sell`,
    `usage_policy`, `default_dir`, `excluded_dynamic`, `rare`, `revision`, `created_at`
)
SELECT 18432, 'bonusbag26_3', 0, 1, 'default_floor', 0, 1, 1, 1.0000, 0, 0, 0, 0, 1, 1, 1, 1, 1, 0, 0,
    0, 0, CURRENT_TIMESTAMP
FROM (SELECT 1) AS `seed`
WHERE NOT EXISTS (SELECT 1 FROM `furniture_definitions`);

-- The bonus rare in the hotel view: one bag for every 120 credits bought.
INSERT INTO `bonus_rare_campaigns` (
    `code`, `furniture_name`, `product_code`, `credits_required`, `source`, `starts_at`, `created_at`
)
SELECT 'bonusbag26_3', 'bonusbag26_3', 'bonusbag26_3', 120, 0, '2026-01-01 00:00:00', CURRENT_TIMESTAMP
FROM (SELECT 1) AS `seed`
WHERE NOT EXISTS (SELECT 1 FROM `bonus_rare_campaigns`);

-- Habbo's reward tracks, Introduction and Habboween 2026, as its client was sent them (RewardTracks,
-- official capture of 2026-10-18), in the order sent. The tracks are filled last. First each task's
-- levels: task, how often, points.
INSERT INTO `reward_track_task_levels` (
    `reward_track_task_id`, `required_count`, `points`, `premium`, `created_at`
)
SELECT `seed`.*, 0, CURRENT_TIMESTAMP FROM (
    -- visit_rooms
    SELECT 1 AS `reward_track_task_id`, 1 AS `required_count`, 10 AS `points`
    UNION ALL SELECT 1, 5, 20 UNION ALL SELECT 1, 20, 30
    -- chat_with_users
    UNION ALL SELECT 2, 5, 10 UNION ALL SELECT 2, 20, 20 UNION ALL SELECT 2, 50, 30 UNION ALL SELECT 2, 200, 40
    -- dance_in_room
    UNION ALL SELECT 3, 1, 20
    -- wave_at_user
    UNION ALL SELECT 4, 1, 10
    -- use_habbicon
    UNION ALL SELECT 5, 1, 10 UNION ALL SELECT 5, 5, 20 UNION ALL SELECT 5, 20, 30
    -- give_respect
    UNION ALL SELECT 6, 3, 10 UNION ALL SELECT 6, 6, 20 UNION ALL SELECT 6, 24, 100
    -- replenish_respect
    UNION ALL SELECT 7, 1, 20 UNION ALL SELECT 7, 3, 40
    -- make_friends
    UNION ALL SELECT 8, 1, 10 UNION ALL SELECT 8, 5, 20 UNION ALL SELECT 8, 10, 30 UNION ALL SELECT 8, 20, 40
    -- pet_a_pet
    UNION ALL SELECT 9, 3, 10 UNION ALL SELECT 9, 6, 20 UNION ALL SELECT 9, 9, 30 UNION ALL SELECT 9, 15, 50
    -- feed_pet
    UNION ALL SELECT 10, 4, 10 UNION ALL SELECT 10, 10, 20 UNION ALL SELECT 10, 40, 50
    -- level_pet
    UNION ALL SELECT 11, 1, 10 UNION ALL SELECT 11, 3, 20 UNION ALL SELECT 11, 6, 50
    UNION ALL SELECT 11, 10, 100
    -- change_motto
    UNION ALL SELECT 12, 1, 30
    -- change_outfit
    UNION ALL SELECT 13, 1, 30
    -- wear_badge
    UNION ALL SELECT 14, 1, 30
    -- close_love_lock
    UNION ALL SELECT 15, 1, 50
    -- use_teleport
    UNION ALL SELECT 16, 1, 20
    -- grab_drink
    UNION ALL SELECT 17, 1, 20
    -- use_furniture
    UNION ALL SELECT 18, 5, 10 UNION ALL SELECT 18, 10, 20 UNION ALL SELECT 18, 20, 30
    -- go_swimming
    UNION ALL SELECT 19, 1, 20
    -- create_room
    UNION ALL SELECT 20, 1, 50
    -- buy_catalog_furni
    UNION ALL SELECT 21, 1, 50
    -- place_furniture
    UNION ALL SELECT 22, 5, 10 UNION ALL SELECT 22, 10, 20 UNION ALL SELECT 22, 20, 30
    -- place_builders_club_furni
    UNION ALL SELECT 23, 10, 10 UNION ALL SELECT 23, 20, 20 UNION ALL SELECT 23, 50, 30
    -- move_furniture
    UNION ALL SELECT 24, 5, 10 UNION ALL SELECT 24, 10, 20 UNION ALL SELECT 24, 20, 30
    -- rotate_furniture
    UNION ALL SELECT 25, 5, 10 UNION ALL SELECT 25, 10, 20
    -- send_messenger_message
    UNION ALL SELECT 26, 5, 10 UNION ALL SELECT 26, 20, 20
    -- send_messenger_invite
    UNION ALL SELECT 27, 1, 30
    -- follow_friend
    UNION ALL SELECT 28, 1, 30
    -- set_relationship_status
    UNION ALL SELECT 29, 1, 30
    -- publish_picture
    UNION ALL SELECT 30, 1, 50
    -- start_campaign
    UNION ALL SELECT 31, 1, 100
    -- game1
    UNION ALL SELECT 32, 1, 100
    -- game2
    UNION ALL SELECT 33, 1, 100
    -- game3
    UNION ALL SELECT 34, 1, 100
    -- game4
    UNION ALL SELECT 35, 1, 100
    -- finish_campaign
    UNION ALL SELECT 36, 1, 200
    -- find_frogs
    UNION ALL SELECT 37, 1, 10 UNION ALL SELECT 37, 10, 20 UNION ALL SELECT 37, 25, 30
    UNION ALL SELECT 37, 40, 40 UNION ALL SELECT 37, 50, 50
    -- grow_plants
    UNION ALL SELECT 38, 1, 10 UNION ALL SELECT 38, 6, 40
    -- greenhouse
    UNION ALL SELECT 39, 1, 100
    -- scratch_pets
    UNION ALL SELECT 40, 3, 10 UNION ALL SELECT 40, 9, 30 UNION ALL SELECT 40, 18, 50
    UNION ALL SELECT 40, 30, 100
    -- feed_pets
    UNION ALL SELECT 41, 1, 10 UNION ALL SELECT 41, 5, 30 UNION ALL SELECT 41, 10, 50
    UNION ALL SELECT 41, 20, 100
    -- level_pets
    UNION ALL SELECT 42, 1, 10 UNION ALL SELECT 42, 3, 30 UNION ALL SELECT 42, 5, 50
    UNION ALL SELECT 42, 10, 100
    -- pet_visit
    UNION ALL SELECT 43, 1, 20
    -- hween_outfit
    UNION ALL SELECT 44, 1, 30
    -- plant_mnstr
    UNION ALL SELECT 45, 1, 30
    -- treat_mnstr
    UNION ALL SELECT 46, 1, 50
    -- breed_mnstr
    UNION ALL SELECT 47, 1, 100
) AS `seed`
WHERE NOT EXISTS (SELECT 1 FROM `reward_tracks`);

-- The tasks.
INSERT INTO `reward_track_tasks` (
    `id`, `reward_track_id`, `task_id`, `action_type`, `sort_order`, `parameter`, `premium`,
    `created_at`
)
SELECT `seed`.*, '', 0, CURRENT_TIMESTAMP FROM (
    SELECT 1 AS `id`, 1 AS `reward_track_id`, 'visit_rooms' AS `task_id`,
        'ENTER_OTHER_USERS_ROOM' AS `action_type`, 0 AS `sort_order`
    UNION ALL SELECT 2, 1, 'chat_with_users', 'CHAT_WITH_SOMEONE', 1
    UNION ALL SELECT 3, 1, 'dance_in_room', 'DANCE', 2
    UNION ALL SELECT 4, 1, 'wave_at_user', 'WAVE', 3
    UNION ALL SELECT 5, 1, 'use_habbicon', 'USE_HABBICON', 4
    UNION ALL SELECT 6, 1, 'give_respect', 'GIVE_RESPECT', 5
    UNION ALL SELECT 7, 1, 'replenish_respect', 'REPLENISH_RESPECT', 6
    UNION ALL SELECT 8, 1, 'make_friends', 'REQUEST_FRIEND', 7
    UNION ALL SELECT 9, 1, 'pet_a_pet', 'PET_RESPECT', 8
    UNION ALL SELECT 10, 1, 'feed_pet', 'PET_EAT', 9
    UNION ALL SELECT 11, 1, 'level_pet', 'PET_LEVEL', 10
    UNION ALL SELECT 12, 1, 'change_motto', 'CHANGE_MOTTO', 11
    UNION ALL SELECT 13, 1, 'change_outfit', 'CHANGE_FIGURE', 12
    UNION ALL SELECT 14, 1, 'wear_badge', 'WEAR_BADGE', 13
    UNION ALL SELECT 15, 1, 'close_love_lock', 'FRIEND_FURNI_LOCKED', 14
    UNION ALL SELECT 16, 1, 'use_teleport', 'TELEPORT', 15
    UNION ALL SELECT 17, 1, 'grab_drink', 'FIND_HAND_ITEM', 16
    UNION ALL SELECT 18, 1, 'use_furniture', 'SWITCH_ITEM_STATE', 17
    UNION ALL SELECT 19, 1, 'go_swimming', 'SWIM', 18
    UNION ALL SELECT 20, 1, 'create_room', 'CREATE_ROOM', 19
    UNION ALL SELECT 21, 1, 'buy_catalog_furni', 'BUY_FROM_CATALOGUE', 20
    UNION ALL SELECT 22, 1, 'place_furniture', 'PLACE_ITEM', 21
    UNION ALL SELECT 23, 1, 'place_builders_club_furni', 'PLACE_BUILDERS_CLUB_FURNI', 22
    UNION ALL SELECT 24, 1, 'move_furniture', 'MOVE_ITEM', 23
    UNION ALL SELECT 25, 1, 'rotate_furniture', 'ROTATE_ITEM', 24
    UNION ALL SELECT 26, 1, 'send_messenger_message', 'SEND_MESSENGER_MESSAGE', 25
    UNION ALL SELECT 27, 1, 'send_messenger_invite', 'SEND_MESSENGER_INVITE', 26
    UNION ALL SELECT 28, 1, 'follow_friend', 'FOLLOW_FRIEND', 27
    UNION ALL SELECT 29, 1, 'set_relationship_status', 'SET_RELATIONSHIP_STATUS', 28
    UNION ALL SELECT 30, 1, 'publish_picture', 'PUBLISH_PICTURE', 29
    UNION ALL SELECT 31, 2, 'start_campaign', 'CUSTOM_WIRED_ACTION', 0
    UNION ALL SELECT 32, 2, 'game1', 'CUSTOM_WIRED_ACTION', 1
    UNION ALL SELECT 33, 2, 'game2', 'CUSTOM_WIRED_ACTION', 2
    UNION ALL SELECT 34, 2, 'game3', 'CUSTOM_WIRED_ACTION', 3
    UNION ALL SELECT 35, 2, 'game4', 'CUSTOM_WIRED_ACTION', 4
    UNION ALL SELECT 36, 2, 'finish_campaign', 'CUSTOM_WIRED_ACTION', 5
    UNION ALL SELECT 37, 2, 'find_frogs', 'CUSTOM_WIRED_ACTION', 6
    UNION ALL SELECT 38, 2, 'grow_plants', 'CUSTOM_WIRED_ACTION', 7
    UNION ALL SELECT 39, 2, 'greenhouse', 'CUSTOM_WIRED_ACTION', 8
    UNION ALL SELECT 40, 2, 'scratch_pets', 'PET_RESPECT', 9
    UNION ALL SELECT 41, 2, 'feed_pets', 'PET_EAT', 10
    UNION ALL SELECT 42, 2, 'level_pets', 'PET_LEVEL', 11
    UNION ALL SELECT 43, 2, 'pet_visit', 'PET_OTHER_USERS_ROOM', 12
    UNION ALL SELECT 44, 2, 'hween_outfit', 'CHANGE_FIGURE', 13
    UNION ALL SELECT 45, 2, 'plant_mnstr', 'PLANT_MONSTER_PLANT', 14
    UNION ALL SELECT 46, 2, 'treat_mnstr', 'TREAT_MONSTER_PLANT', 15
    UNION ALL SELECT 47, 2, 'breed_mnstr', 'BREED_MONSTER_PLANT', 16
) AS `seed`
WHERE NOT EXISTS (SELECT 1 FROM `reward_tracks`);

-- The prizes.
INSERT INTO `reward_track_prizes` (
    `reward_track_id`, `prize_id`, `required_points`, `product_type`, `reward_type_id`, `extra_params`,
    `amount`, `premium`, `sort_order`, `name`, `created_at`
)
SELECT `seed`.*, '', CURRENT_TIMESTAMP FROM (
    -- introduction
    SELECT 1 AS `reward_track_id`, 'free_001' AS `prize_id`, 50 AS `required_points`,
        12 AS `product_type`, '28' AS `reward_type_id`, '' AS `extra_params`, 1 AS `amount`,
        0 AS `premium`, 0 AS `sort_order`
    UNION ALL SELECT 1, 'free_002', 100, 12, '29', '', 1, 0, 1
    UNION ALL SELECT 1, 'premium_001', 100, 12, '50', '', 1, 1, 2
    UNION ALL SELECT 1, 'free_003', 150, 12, '30', '', 1, 0, 3
    UNION ALL SELECT 1, 'free_004', 200, 8, '0', '', 50, 0, 4
    UNION ALL SELECT 1, 'premium_002', 200, 12, '51', '', 1, 1, 5
    UNION ALL SELECT 1, 'free_005', 250, 12, '31', '', 1, 0, 6
    UNION ALL SELECT 1, 'free_006', 300, 12, '32', '', 1, 0, 7
    UNION ALL SELECT 1, 'premium_003', 300, 12, '52', '', 1, 1, 8
    UNION ALL SELECT 1, 'free_007', 350, 12, '33', '', 1, 0, 9
    UNION ALL SELECT 1, 'free_008', 400, 10, '1', '1 0 ABABAB', 1, 0, 10
    UNION ALL SELECT 1, 'premium_004', 400, 10, '2', '2 0 88E70D', 1, 1, 11
    UNION ALL SELECT 1, 'free_009', 450, 12, '34', '', 1, 0, 12
    UNION ALL SELECT 1, 'free_010', 500, 1, '1534', '', 10, 0, 13
    UNION ALL SELECT 1, 'premium_005', 500, 1, '2131', '', 10, 1, 14
    UNION ALL SELECT 1, 'free_011', 550, 12, '35', '', 1, 0, 15
    UNION ALL SELECT 1, 'free_012', 600, 12, '36', '', 1, 0, 16
    UNION ALL SELECT 1, 'premium_006', 600, 12, '53', '', 1, 1, 17
    UNION ALL SELECT 1, 'free_013', 650, 4, 'ACH_TraderPass1', '', 1, 0, 18
    UNION ALL SELECT 1, 'free_014', 700, 12, '37', '', 1, 0, 19
    UNION ALL SELECT 1, 'premium_007', 700, 12, '54', '', 1, 1, 20
    UNION ALL SELECT 1, 'free_015', 750, 1, '195', '', 1, 0, 21
    UNION ALL SELECT 1, 'free_016', 800, 12, '39', '', 1, 0, 22
    UNION ALL SELECT 1, 'premium_008', 800, 1, '4582', '', 1, 1, 23
    UNION ALL SELECT 1, 'free_017', 850, 12, '40', '', 1, 0, 24
    UNION ALL SELECT 1, 'free_018', 900, 12, '41', '', 1, 0, 25
    UNION ALL SELECT 1, 'premium_009', 900, 12, '55', '', 1, 1, 26
    UNION ALL SELECT 1, 'free_019', 950, 8, '0', '', 50, 0, 27
    UNION ALL SELECT 1, 'free_020', 1000, 12, '42', '', 1, 0, 28
    UNION ALL SELECT 1, 'premium_010', 1000, 12, '56', '', 1, 1, 29
    UNION ALL SELECT 1, 'free_021', 1050, 12, '43', '', 1, 0, 30
    UNION ALL SELECT 1, 'free_022', 1100, 1, '18976', '', 1, 0, 31
    UNION ALL SELECT 1, 'premium_011', 1100, 6, 'GENERIC', 'hr-3020-34.hd-3091-2.ch-225-92.lg-3058-100.sh-3089-1338.ca-3084-78-108.wa-2005', 1, 1, 32
    UNION ALL SELECT 1, 'free_023', 1150, 12, '44', '', 1, 0, 33
    UNION ALL SELECT 1, 'free_024', 1200, 1, '18490', '', 1, 0, 34
    UNION ALL SELECT 1, 'premium_012', 1200, 12, '57', '', 1, 1, 35
    UNION ALL SELECT 1, 'free_025', 1250, 12, '45', '', 1, 0, 36
    UNION ALL SELECT 1, 'free_026', 1300, 12, '46', '', 1, 0, 37
    UNION ALL SELECT 1, 'premium_013', 1300, 12, '58', '', 1, 1, 38
    UNION ALL SELECT 1, 'free_027', 1350, 12, '47', '', 1, 0, 39
    UNION ALL SELECT 1, 'premium_014', 1350, 8, '5', '', 25, 1, 40
    UNION ALL SELECT 1, 'free_028', 1400, 12, '48', '', 1, 0, 41
    UNION ALL SELECT 1, 'premium_015', 1400, 1, '6348', '', 1, 1, 42
    UNION ALL SELECT 1, 'free_029', 1450, 8, '0', '', 100, 0, 43
    UNION ALL SELECT 1, 'premium_016', 1450, 8, '5', '', 25, 1, 44
    UNION ALL SELECT 1, 'free_030', 1500, 1, '18975', '', 1, 0, 45
    UNION ALL SELECT 1, 'premium_017', 1500, 12, '59', '', 1, 1, 46
    UNION ALL SELECT 1, 'free_031', 1650, 4, 'JRH31', '', 1, 0, 47
    UNION ALL SELECT 1, 'premium_018', 1650, 4, 'JRH32', '', 1, 1, 48
    -- habboween2026
    UNION ALL SELECT 2, 'free1', 100, 12, '72', '', 1, 0, 0
    UNION ALL SELECT 2, 'premium1', 100, 8, '0', '', 250, 1, 1
    UNION ALL SELECT 2, 'free2', 150, 8, '104', '', 100, 0, 2
    UNION ALL SELECT 2, 'premium2', 150, 8, '104', '', 100, 1, 3
    UNION ALL SELECT 2, 'free3', 200, 12, '73', '', 1, 0, 4
    UNION ALL SELECT 2, 'premium3', 200, 1, '4582', '', 1, 1, 5
    UNION ALL SELECT 2, 'free4', 250, 8, '104', '', 100, 0, 6
    UNION ALL SELECT 2, 'premium4', 250, 8, '104', '', 100, 1, 7
    UNION ALL SELECT 2, 'free5', 300, 1, '14388', '', 1, 0, 8
    UNION ALL SELECT 2, 'premium5', 300, 1, '19144', '', 1, 1, 9
    UNION ALL SELECT 2, 'free6', 350, 1, '19112', '', 1, 0, 10
    UNION ALL SELECT 2, 'premium6', 350, 1, '4593', '', 3, 1, 11
    UNION ALL SELECT 2, 'free7', 400, 8, '104', '', 100, 0, 12
    UNION ALL SELECT 2, 'premium7', 400, 8, '104', '', 100, 1, 13
    UNION ALL SELECT 2, 'free8', 450, 12, '74', '', 1, 0, 14
    UNION ALL SELECT 2, 'premium8', 450, 1, '19120', '', 1, 1, 15
    UNION ALL SELECT 2, 'free9', 500, 8, '104', '', 100, 0, 16
    UNION ALL SELECT 2, 'premium9', 500, 8, '104', '', 100, 1, 17
    UNION ALL SELECT 2, 'free10', 550, 12, '75', '', 1, 0, 18
    UNION ALL SELECT 2, 'premium10', 550, 8, '5', '', 10, 1, 19
    UNION ALL SELECT 2, 'free11', 600, 1, '19129', '', 1, 0, 20
    UNION ALL SELECT 2, 'premium11', 600, 8, '0', '', 250, 1, 21
    UNION ALL SELECT 2, 'free12', 650, 8, '104', '', 100, 0, 22
    UNION ALL SELECT 2, 'premium12', 650, 8, '104', '', 100, 1, 23
    UNION ALL SELECT 2, 'free13', 700, 12, '76', '', 1, 0, 24
    UNION ALL SELECT 2, 'premium13', 700, 1, '19128', '', 1, 1, 25
    UNION ALL SELECT 2, 'free14', 750, 1, '14388', '', 1, 0, 26
    UNION ALL SELECT 2, 'premium14', 750, 8, '7', '', 10, 1, 27
    UNION ALL SELECT 2, 'free15', 800, 8, '104', '', 100, 0, 28
    UNION ALL SELECT 2, 'premium15', 800, 8, '104', '', 100, 1, 29
    UNION ALL SELECT 2, 'free16', 850, 12, '77', '', 1, 0, 30
    UNION ALL SELECT 2, 'premium16', 850, 8, '0', '', 300, 1, 31
    UNION ALL SELECT 2, 'free17', 900, 1, '19110', '', 1, 0, 32
    UNION ALL SELECT 2, 'premium17', 900, 1, '4578', '', 1, 1, 33
    UNION ALL SELECT 2, 'free18', 950, 8, '104', '', 100, 0, 34
    UNION ALL SELECT 2, 'premium18', 950, 8, '104', '', 100, 1, 35
    UNION ALL SELECT 2, 'free19', 1000, 12, '78', '', 1, 0, 36
    UNION ALL SELECT 2, 'premium19', 1000, 6, 'GENERIC', 'hr-3020-34.hd-3091-2.ch-225-92.lg-3058-100.sh-3089-1338.ca-3084-78-108.wa-2005', 1, 1, 37
    UNION ALL SELECT 2, 'free20', 1050, 8, '104', '', 100, 0, 38
    UNION ALL SELECT 2, 'premium20', 1050, 8, '104', '', 100, 1, 39
    UNION ALL SELECT 2, 'free21', 1100, 12, '79', '', 1, 0, 40
    UNION ALL SELECT 2, 'premium21', 1100, 8, '0', '', 400, 1, 41
    UNION ALL SELECT 2, 'free22', 1150, 8, '104', '', 150, 0, 42
    UNION ALL SELECT 2, 'premium22', 1150, 8, '104', '', 150, 1, 43
    UNION ALL SELECT 2, 'free23', 1200, 1, '19141', '', 1, 0, 44
    UNION ALL SELECT 2, 'premium23', 1200, 1, '19412', '', 1, 1, 45
    UNION ALL SELECT 2, 'free24', 1250, 8, '104', '', 150, 0, 46
    UNION ALL SELECT 2, 'premium24', 1250, 8, '104', '', 150, 1, 47
    UNION ALL SELECT 2, 'free25', 1300, 12, '80', '', 1, 0, 48
    UNION ALL SELECT 2, 'premium25', 1300, 8, '7', '', 25, 1, 49
    UNION ALL SELECT 2, 'free26', 1350, 8, '104', '', 200, 0, 50
    UNION ALL SELECT 2, 'premium26', 1350, 8, '104', '', 200, 1, 51
    UNION ALL SELECT 2, 'free27', 1400, 1, '19109', '', 1, 0, 52
    UNION ALL SELECT 2, 'premium27', 1400, 1, '2131', '', 5, 1, 53
    UNION ALL SELECT 2, 'free28', 1450, 8, '104', '', 200, 0, 54
    UNION ALL SELECT 2, 'premium28', 1450, 8, '104', '', 200, 1, 55
    UNION ALL SELECT 2, 'free29', 1500, 12, '81', '', 1, 0, 56
    UNION ALL SELECT 2, 'premium29', 1500, 8, '5', '', 25, 1, 57
    UNION ALL SELECT 2, 'free30', 1650, 4, 'DAD18', '', 1, 0, 58
    UNION ALL SELECT 2, 'premium30', 1650, 4, 'DAD19', '', 1, 1, 59
) AS `seed`
WHERE NOT EXISTS (SELECT 1 FROM `reward_tracks`);

-- The tracks themselves.
INSERT INTO `reward_tracks` (
    `id`, `track_id`, `theme`, `sort_order`, `premium_cost_credits`, `premium_cost_diamonds`, `enabled`,
    `has_premium`, `premium_task_points_boost`, `premium_instant_points`, `created_at`
)
SELECT `seed`.*, 1, 1, 1.2, 0, CURRENT_TIMESTAMP FROM (
    SELECT 1 AS `id`, 'introduction' AS `track_id`, 'blue' AS `theme`, 0 AS `sort_order`,
        100 AS `premium_cost_credits`, 100 AS `premium_cost_diamonds`
    UNION ALL SELECT 2, 'habboween2026', 'red', 1, 75, 75
) AS `seed`
WHERE NOT EXISTS (SELECT 1 FROM `reward_tracks`);

-- The catalog's root page, which every other page hangs under, and the three Habbo Club memberships on
-- a hidden page (display 3): the client asks for them by what they are, not by where they sit. Give
-- the page a layout and show it to make it a page of the catalog. A gift carries one piece of furni,
-- so they can't be gifted. product_type 5 is the client's 'h', subscription_type 0 Habbo Club.
INSERT INTO `catalog_products` (
    `offer_id`, `product_type`, `subscription_type`, `subscription_days`, `quantity`, `created_at`
)
SELECT `seed`.*, 1, CURRENT_TIMESTAMP FROM (
    SELECT 1 AS `offer_id`, 5 AS `product_type`, 0 AS `subscription_type`, 31 AS `subscription_days`
    UNION ALL SELECT 2, 5, 0, 93
    UNION ALL SELECT 3, 5, 0, 372
) AS `seed`
WHERE NOT EXISTS (SELECT 1 FROM `catalog_pages`);

INSERT INTO `catalog_offers` (
    `id`, `localization_id`, `cost_credits`, `sort_order`, `page_id`, `cost_currency`, `can_gift`,
    `can_bundle`, `club_level`, `visible`, `created_at`
)
SELECT `seed`.*, 2, 0, 0, 0, 0, 1, CURRENT_TIMESTAMP FROM (
    SELECT 1 AS `id`, 'habbo_club_1_month' AS `localization_id`, 25 AS `cost_credits`, 0 AS `sort_order`
    UNION ALL SELECT 2, 'habbo_club_3_months', 60, 1
    UNION ALL SELECT 3, 'habbo_club_12_months', 200, 2
) AS `seed`
WHERE NOT EXISTS (SELECT 1 FROM `catalog_pages`);

INSERT INTO `catalog_pages` (
    `id`, `parent_id`, `localization`, `name`, `sort_order`, `display`, `icon`, `layout`, `folder_only`,
    `min_rank`, `safe_from_imports`, `created_at`
)
SELECT `seed`.*, 0, 'default_3x3', 0, 1, 0, CURRENT_TIMESTAMP FROM (
    SELECT 1 AS `id`, NULL AS `parent_id`, 'Catalog' AS `localization`, 'root' AS `name`,
        0 AS `sort_order`, 2 AS `display`
    UNION ALL SELECT 2, 1, 'club_buy', 'Habbo Club', 1000, 3
) AS `seed`
WHERE NOT EXISTS (SELECT 1 FROM `catalog_pages`);

SET FOREIGN_KEY_CHECKS = 1;
