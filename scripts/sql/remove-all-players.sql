-- Begins a hotel again. REMOVES EVERY PLAYER and everything they own or left behind: rooms, furniture,
-- pets, bots, guilds, friends, messages, badges, wallets, achievements, sanctions, logs and sign-ins. The
-- ids start over. A new hotel never needs this file.
--
-- Keeps the hotel's setup: the catalog, furniture and badge definitions, currency types, permission
-- groups, room models, navigator categories, pet breeds, chat styles, guild badge parts and colours,
-- content packs, and the migration history. Setup that says which staff member made it forgets who.
--
-- It can't empty what is not in the server's own tables, where the next player or room of an id finds
-- what the last one left: a plugin's tables (uninstall it with its data, or empty them yourself), and the
-- room thumbnails, files named by room id in the thumbnails folder of Turbo:Camera:StoragePath.
--
-- A new table that names a player, a room or a guild is added here; RemoveAllPlayersSqlTests fails until
-- it is.
--
-- Stop the server first: grains hold player and room state in memory and would write it back.
-- Back up first: there is no undo. Works on MariaDB and MySQL 8.
--
-- Afterwards the hotel has no owner and no one has panel access. Start it, then run
-- Turbo.Main setup --data none, which hands out the link its owner makes their account on
-- (docs/installation.md).

SET FOREIGN_KEY_CHECKS = 0;

-- Rooms and what is in them
TRUNCATE TABLE room_bans;
TRUNCATE TABLE room_chatlogs;
TRUNCATE TABLE room_entry_logs;
TRUNCATE TABLE room_events;
TRUNCATE TABLE room_filter_words;
TRUNCATE TABLE room_mutes;
TRUNCATE TABLE room_raid_protection;
TRUNCATE TABLE room_ratings;
TRUNCATE TABLE room_rights;
TRUNCATE TABLE room_wired_logs;
TRUNCATE TABLE navigator_public_rooms;
TRUNCATE TABLE starter_rooms;
TRUNCATE TABLE furniture;
TRUNCATE TABLE builders_club_furniture;
TRUNCATE TABLE wired_chests;
TRUNCATE TABLE wired_chest_transaction_entries;
TRUNCATE TABLE wired_chest_transactions;
TRUNCATE TABLE wired_link_endpoints;
TRUNCATE TABLE wired_link_networks;
TRUNCATE TABLE bots;
TRUNCATE TABLE pets;
TRUNCATE TABLE pet_nutrition_operations;
TRUNCATE TABLE pet_respect_operations;
TRUNCATE TABLE guild_forum_messages;
TRUNCATE TABLE guild_forum_read_markers;
TRUNCATE TABLE guild_forum_threads;
TRUNCATE TABLE guild_forums;
TRUNCATE TABLE guild_invitations;
TRUNCATE TABLE guild_members;
TRUNCATE TABLE guilds;
-- Staff write a poll for one room, so it goes with the room.
TRUNCATE TABLE player_room_polls;
TRUNCATE TABLE room_poll_answers;
TRUNCATE TABLE room_poll_choices;
TRUNCATE TABLE room_poll_questions;
TRUNCATE TABLE room_polls;
TRUNCATE TABLE rooms;
-- A content pack keeps what it gave, but not the rooms it built: it would take the next room of the id for
-- its own. Installed again, it builds them anew.
DELETE FROM content_pack_items WHERE section = 'rooms';
-- The floor plans players drew (room_<id>); the models rooms are made from stay.
DELETE FROM room_models WHERE custom = 1;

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

-- Purchases, trades and what moved
TRUNCATE TABLE bonus_rare_receipts;
TRUNCATE TABLE currency_ledger;
TRUNCATE TABLE furniture_grant_receipts;
TRUNCATE TABLE furniture_trade_receipts;
TRUNCATE TABLE marketplace_offers;
TRUNCATE TABLE marketplace_tokens;
TRUNCATE TABLE open_charges;
TRUNCATE TABLE voucher_redemptions;
TRUNCATE TABLE wallet_credit_receipts;
TRUNCATE TABLE asset_reversal_receipts;
-- Not truncated: its ids must go on. Whatever reads the movements, plugins too, asks for those after the
-- last id it read, which for the server's own ledger is in movement_consumer_cursors, kept.
DELETE FROM asset_movement_outbox;

-- The players and everything of theirs
TRUNCATE TABLE ai_conversations;
TRUNCATE TABLE community_goal_contributions;
TRUNCATE TABLE game_player_results;
TRUNCATE TABLE moderator_tool_preferences;
TRUNCATE TABLE player_badges;
TRUNCATE TABLE player_bonus_rare_progress;
TRUNCATE TABLE player_bound_clothing;
TRUNCATE TABLE player_campaign_calendar_doors;
TRUNCATE TABLE player_catalog_additions;
TRUNCATE TABLE player_chat_styles_owned;
TRUNCATE TABLE player_club_gifts;
TRUNCATE TABLE player_currencies;
TRUNCATE TABLE player_custom_filter_words;
TRUNCATE TABLE player_daily_tasks;
TRUNCATE TABLE player_discord_links;
TRUNCATE TABLE player_effects;
TRUNCATE TABLE player_favorite_rooms;
TRUNCATE TABLE player_figure_sets;
TRUNCATE TABLE player_habbicons;
TRUNCATE TABLE player_hc_paydays;
TRUNCATE TABLE player_income_rewards;
TRUNCATE TABLE player_navigator_collapsed_categories;
TRUNCATE TABLE player_navigator_saved_searches;
TRUNCATE TABLE player_navigator_view_modes;
TRUNCATE TABLE player_online_rewards;
TRUNCATE TABLE player_outfits;
TRUNCATE TABLE player_pending_notifications;
TRUNCATE TABLE player_permission_groups;
TRUNCATE TABLE player_permission_meta;
TRUNCATE TABLE player_permission_nodes;
TRUNCATE TABLE player_product_claims;
TRUNCATE TABLE player_quests;
TRUNCATE TABLE player_reserved_names;
TRUNCATE TABLE player_resolutions;
TRUNCATE TABLE player_reward_tracks;
TRUNCATE TABLE player_sanctions;
TRUNCATE TABLE player_settings;
TRUNCATE TABLE player_subscriptions;
TRUNCATE TABLE player_targeted_offers;
TRUNCATE TABLE player_themes;
TRUNCATE TABLE player_unseen_items;
TRUNCATE TABLE ltd_raffle_entries;
TRUNCATE TABLE security_tickets;
TRUNCATE TABLE web_sessions;
TRUNCATE TABLE admin_passkeys;
TRUNCATE TABLE admin_sessions;
TRUNCATE TABLE admin_setup_links;
TRUNCATE TABLE players;

-- Reports, logs and audits about players
TRUNCATE TABLE cfh_report_chat_lines;
TRUNCATE TABLE cfh_reports;
TRUNCATE TABLE approvals;
TRUNCATE TABLE ai_usage;
TRUNCATE TABLE client_event_logs;
TRUNCATE TABLE client_lag_warnings;
TRUNCATE TABLE client_latency_reports;
TRUNCATE TABLE client_login_steps;
TRUNCATE TABLE client_performance_logs;
TRUNCATE TABLE client_telemetry_daily;
TRUNCATE TABLE command_logs;
TRUNCATE TABLE permission_audit;
TRUNCATE TABLE performance_logs;

SET FOREIGN_KEY_CHECKS = 1;

-- Limited editions were sold to players who are gone: every series is unsold again.
UPDATE ltd_series SET remaining_quantity = total_quantity, has_raffle_finished = 0;

-- The same for vouchers: none has been redeemed.
UPDATE vouchers SET uses = 0;

-- What staff made stays, without who made it: their id is the next player's. Zero and NULL are nobody.
UPDATE asset_broken_ignores SET player_id = 0;
UPDATE asset_publishes SET player_id = 0;
UPDATE catalog_backups SET player_id = 0;
UPDATE client_releases SET player_id = 0;
UPDATE content_packs SET room_owner = NULL;
UPDATE gamedata_change_sets SET player_id = NULL;
UPDATE gamedata_themes SET audience_players = '[]';
UPDATE server_setting_changes SET player_id = NULL;
