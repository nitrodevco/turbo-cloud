-- Rows an old hotel still has as an older Turbo wrote them. Migrations change tables, not rows, so
-- a hotel last started before a date below runs that date's part once, after the migrations. Every
-- other hotel needs none of this: a new one has no such rows, and one that ran a version of Turbo
-- from between the date and 2026-12-24 had it done by a migration.
--
-- Stop the server, back up, run `Turbo.Main migrate`, then this file (or only the parts you need),
-- then start. Each part finds the old rows by what they still hold, so it can be run twice, except the
-- three that say to run them once only. Works on MariaDB and MySQL 8.
--
-- What a newer version starts a new hotel with (topics, quests, room models...) is not here: the files
-- in fresh-start/ fill the tables that are still empty.

-- == 2026-09-28: perk flags become permission nodes
--
-- Needed if players.perk_flags was ever set by hand or by a CMS: nothing reads the column now. Only
-- a set flag the `default` group does not grant becomes a node; an unset one is no denial. Run it once
-- only: a node staff took from a player since then would come back.
INSERT IGNORE INTO `player_permission_nodes` (`player_id`, `node`, `value`, `is_temporary`)
SELECT `p`.`id`, `flags`.`node`, 1, 0
FROM `players` AS `p`
JOIN (
    SELECT 2 AS `flag`, 'perk.vote_in_competitions' AS `node`
    UNION ALL SELECT 16, 'perk.judge_chat_reviews'
    UNION ALL SELECT 64, 'perk.guide_tool'
    UNION ALL SELECT 2048, 'room.floorplan.large'
    UNION ALL SELECT 8192, 'perk.navigator.phase_one'
) AS `flags` ON (`p`.`perk_flags` & `flags`.`flag`) <> 0;

-- == 2026-10-07: Builders Club furni in the client's id band
--
-- Needed if Builders Club furni stood in rooms: the client takes the old ids (from 0x7FFE0000) for
-- ordinary furni and shows a borrowed one as the player's own. 65536 is the way to 0x7FFF0000.
UPDATE `builders_club_furniture`
SET `room_object_id` = `room_object_id` + 65536
WHERE `room_object_id` >= 2147352576 AND `room_object_id` < 2147418112
ORDER BY `room_object_id` DESC;

-- == 2026-10-08: monsterplants without a body
--
-- Needed if monsterplants were planted: the client draws one with no body part as a white blob. Each
-- gets one of the twelve, picked by its id, in its own palette.
UPDATE `pets`
SET `custom_parts` = CONCAT('1 ', 1 + MOD(`id`, 12), ' ', `palette_id`)
WHERE `type_id` = 16 AND (`custom_parts` IS NULL OR `custom_parts` = '');

-- == 2026-10-08 and 2026-10-17: gamedata addresses follow their files
--
-- Needed if the hotel serves its own gamedata: these client variables then carry the address of the
-- file's current build. Run it once only: a variable staff gave an address of its own since then (a
-- CDN's, say) would follow the hotel's file again.
UPDATE `gamedata_variables` SET `linked_file` = 'furnidata_json', `setting_path` = NULL
WHERE `variable_key` = 'furnituredata.url';
UPDATE `gamedata_variables` SET `linked_file` = 'productdata_json', `setting_path` = NULL
WHERE `variable_key` = 'productdata.url';
UPDATE `gamedata_variables` SET `linked_file` = 'external_flash_texts', `setting_path` = NULL
WHERE `variable_key` = 'gamedata.urls.externalTexts';
UPDATE `gamedata_variables` SET `linked_file` = 'figuredata_json', `setting_path` = NULL
WHERE `variable_key` = 'figuredata.url';
UPDATE `gamedata_variables` SET `linked_file` = 'figuremap_json', `setting_path` = NULL
WHERE `variable_key` = 'figuremap.url';
UPDATE `gamedata_variables` SET `linked_file` = 'effectmap_json', `setting_path` = NULL
WHERE `variable_key` = 'effectmap.url';
INSERT IGNORE INTO `gamedata_variables` (`variable_key`, `value`, `linked_file`) VALUES
    ('furnituredata.url', '"/gamedata/furnidata_json/0"', 'furnidata_json'),
    ('productdata.url', '"/gamedata/productdata_json/0"', 'productdata_json'),
    ('gamedata.urls.externalTexts', '"/gamedata/external_flash_texts/0"', 'external_flash_texts'),
    ('figuredata.url', '"/gamedata/figuredata_json/0"', 'figuredata_json'),
    ('figuremap.url', '"/gamedata/figuremap_json/0"', 'figuremap_json'),
    ('effectmap.url', '"/gamedata/effectmap_json/0"', 'effectmap_json');

-- == 2026-10-17: starter room pictures under /gamedata
--
-- Needed if the hotel has starter rooms and has not added or removed one since, which writes the
-- address anew: a reverse proxy passes only /gamedata on, so the old address reached the website.
UPDATE `gamedata_variables`
SET `value` = REPLACE(`value`, '/starter-rooms/', '/gamedata/starter-rooms/')
WHERE `variable_key` = 'new.user.flow.room.image.url'
    AND `value` LIKE '%/starter-rooms/%'
    AND `value` NOT LIKE '%/gamedata/starter-rooms/%';

-- == 2026-10-18: usage and states of the wired game furni
--
-- Needed if the furniture came from the data dump Turbo hotels shared before then, which had room
-- rights and a state too many for these. The values are those of Habbo's own rooms (official capture
-- of 24 game rooms); usage 0 is nobody, 1 room rights, 2 everyone. Only a definition still on the
-- dump's values changes.
UPDATE `furniture_definitions` SET `usage_policy` = 0, `total_states` = 2
WHERE `name` IN (
    'wf_arrowplate', 'wf_arrowplate_8dir', 'wf_ringplate', 'wf_pressureplate', 'wf_blob', 'wf_blob2'
) AND `usage_policy` = 1 AND `total_states` = 3;
UPDATE `furniture_definitions` SET `total_states` = 2
WHERE `name` IN ('wf_antenna1', 'wf_antenna2', 'wf_firegate', 'wf_glassdoor', 'wf_glowball')
    AND `usage_policy` = 1 AND `total_states` = 3;
UPDATE `furniture_definitions` SET `usage_policy` = 0
WHERE `usage_policy` = 1
    AND ((`name` = 'wf_button_arrow' AND `total_states` = 2)
        OR (`name` IN ('wf_tile1', 'wf_tile2') AND `total_states` = 10));
UPDATE `furniture_definitions` SET `usage_policy` = 2
WHERE `usage_policy` = 1
    AND ((`name` = 'wf_floor_switch1' AND `total_states` = 2)
        OR (`name` = 'wf_floor_switch2' AND `total_states` = 4));

-- == 2026-10-18: list settings kept whole
--
-- Needed if a list or map was saved in the admin panel's settings: only what went beyond the defaults
-- was kept. Each takes the value staff saved, as the setting's history has it.
UPDATE `server_settings` AS `s`
JOIN `server_setting_changes` AS `c`
    ON `c`.`id` = (
        SELECT MAX(`l`.`id`) FROM `server_setting_changes` AS `l`
        WHERE `l`.`setting_path` = `s`.`setting_path`
    )
SET `s`.`value` = `c`.`after`
WHERE `c`.`secret` = 0
    AND `c`.`after` IS NOT NULL
    AND LEFT(TRIM(`s`.`value`), 1) IN ('[', '{')
    AND LEFT(TRIM(`c`.`after`), 1) IN ('[', '{');

-- == 2026-10-21: room backgrounds and the 300 billboard stack flat
--
-- Needed if rooms stack these: Habbo sends them with stack height 0, and at 1 each background stands
-- a tile above the one below and its picture moves. The colour variants (ads_background*1) too.
UPDATE `furniture_definitions` SET `stack_height` = 0
WHERE `stack_height` = 1
    AND (`name` IN ('ads_background', 'ads_mpu_300')
        OR `name` LIKE 'ads_background*%' OR `name` LIKE 'ads_mpu_300*%');

-- == 2026-10-26: themes from before themes had an audience
--
-- Needed if the hotel had themes installed: a theme without a row is in development and reaches only
-- staff. This marker has the next start set every theme loaded then Live, and goes. Nothing happens
-- where a theme has a row already.
INSERT INTO `gamedata_themes` (
    `plugin_key`, `status`, `is_default`, `selectable`, `audience_players`, `audience_groups`,
    `updated_at`, `created_at`
)
SELECT '*', 0, 0, 0, '[]', '[]', UTC_TIMESTAMP(6), UTC_TIMESTAMP(6)
FROM (SELECT 1) AS `marker`
WHERE NOT EXISTS (SELECT 1 FROM `gamedata_themes`);

-- == 2026-11-22: room limits move to the room settings
--
-- Needed if staff changed one of these under Turbo:Navigator in the admin panel: that copy is gone.
-- Each moves to its Turbo:Rooms setting, unless that has a value of its own; what is left goes.
UPDATE `server_settings` AS `moved`
LEFT JOIN `server_settings` AS `held` ON `held`.`setting_path` = 'Turbo:Rooms:RoomNameMinLength'
SET `moved`.`setting_path` = 'Turbo:Rooms:RoomNameMinLength'
WHERE `moved`.`setting_path` = 'Turbo:Navigator:RoomNameMinLength' AND `held`.`id` IS NULL;
UPDATE `server_settings` AS `moved`
LEFT JOIN `server_settings` AS `held` ON `held`.`setting_path` = 'Turbo:Rooms:RoomNameMaxLength'
SET `moved`.`setting_path` = 'Turbo:Rooms:RoomNameMaxLength'
WHERE `moved`.`setting_path` = 'Turbo:Navigator:RoomNameMaxLength' AND `held`.`id` IS NULL;
UPDATE `server_settings` AS `moved`
LEFT JOIN `server_settings` AS `held` ON `held`.`setting_path` = 'Turbo:Rooms:RoomDescriptionMaxLength'
SET `moved`.`setting_path` = 'Turbo:Rooms:RoomDescriptionMaxLength'
WHERE `moved`.`setting_path` = 'Turbo:Navigator:RoomDescriptionMaxLength' AND `held`.`id` IS NULL;
UPDATE `server_settings` AS `moved`
LEFT JOIN `server_settings` AS `held` ON `held`.`setting_path` = 'Turbo:Rooms:MaxPlayersLimit'
SET `moved`.`setting_path` = 'Turbo:Rooms:MaxPlayersLimit'
WHERE `moved`.`setting_path` = 'Turbo:Navigator:MaxPlayersLimit' AND `held`.`id` IS NULL;
UPDATE `server_settings` AS `moved`
LEFT JOIN `server_settings` AS `held` ON `held`.`setting_path` = 'Turbo:Rooms:RoomTagsMax'
SET `moved`.`setting_path` = 'Turbo:Rooms:RoomTagsMax'
WHERE `moved`.`setting_path` = 'Turbo:Navigator:MaxTagsPerRoom' AND `held`.`id` IS NULL;
UPDATE `server_settings` AS `moved`
LEFT JOIN `server_settings` AS `held` ON `held`.`setting_path` = 'Turbo:Rooms:RoomTagMaxLength'
SET `moved`.`setting_path` = 'Turbo:Rooms:RoomTagMaxLength'
WHERE `moved`.`setting_path` = 'Turbo:Navigator:MaxTagLength' AND `held`.`id` IS NULL;
DELETE FROM `server_settings` WHERE `setting_path` IN (
    'Turbo:Navigator:RoomNameMinLength',
    'Turbo:Navigator:RoomNameMaxLength',
    'Turbo:Navigator:RoomDescriptionMaxLength',
    'Turbo:Navigator:MaxPlayersLimit',
    'Turbo:Navigator:MaxTagsPerRoom',
    'Turbo:Navigator:MaxTagLength'
);

-- == 2026-12-16: badges of the closed Canadian hotel
--
-- Tidies the panel's asset list, nothing a player sees: a sync listed these badges (..._HHCA.gif) and
-- no longer does. One staff uploaded stays, and so does every picture in the asset folder. kind 8 is
-- a badge, source 0 Habbo.
DELETE FROM `asset_bundles`
WHERE `kind` = 8 AND `source` = 0 AND UPPER(SUBSTR(`name`, -9)) = '_HHCA.GIF';

-- == 2026-12-20: furniture directions read in degrees
--
-- Needed only if the hotel ran a version from 2026-12-20 itself, which read them in degrees (90, 180);
-- they are room directions (0 to 7) since the next day. The next furniture import reads the files of
-- the rows emptied here again.
UPDATE `habbo_furniture_assets` SET `directions` = NULL WHERE `directions` REGEXP '[0-9][0-9]';

-- == 2026-12-25: the gamedata's public address is the whole one
--
-- Needed if Turbo:Gamedata:PublicUrl was set in the admin panel: Turbo put /gamedata behind it, and
-- uses it as it is now. Run it once only: an address given since then may end in something else. One
-- set in a file or an environment variable is yours to change (docs/upgrading.md).
UPDATE `server_settings`
SET `value` = CONCAT(SUBSTR(`value`, 1, LENGTH(`value`) - 2), '"')
WHERE `setting_path` = 'Turbo:Gamedata:PublicUrl' AND `value` LIKE '%/"';
UPDATE `server_settings`
SET `value` = CONCAT(SUBSTR(`value`, 1, LENGTH(`value`) - 1), '/gamedata"')
WHERE `setting_path` = 'Turbo:Gamedata:PublicUrl'
    AND `value` <> '""'
    AND `value` NOT LIKE '%/gamedata"';

-- == 2026-12-26: groups whose members may decorate
--
-- Needed if groups were imported from Morningstar before this date: the import stored 2 for a group
-- whose members may decorate the homeroom, and the client's own number for that is 0. A group saved
-- in the client with the setting on has 0 already.
UPDATE `guilds` SET `rights_level` = 0 WHERE `rights_level` = 2;

-- == 2026-12-27: the encryption key is kept with the packet ids
--
-- Needed only if encryption was on (Turbo:Crypto:Enabled) in a version from 2026-12-27 itself, which
-- kept the key pair as a setting. Without this part the server makes a new pair, and players can't
-- enter until the client is published again. CHAR(92) is the backslash of a + as JSON has it.
UPDATE `packet_manifests`
SET `key_pair` = (
    SELECT REPLACE(REPLACE(`value`, '"', ''), CONCAT(CHAR(92), 'u002B'), '+')
    FROM `server_settings`
    WHERE `setting_path` = 'Turbo:Crypto:KeyPair' AND `value` <> '""'
)
WHERE `slot` = 0 AND `key_pair` IS NULL;
DELETE FROM `server_settings` WHERE `setting_path` = 'Turbo:Crypto:KeyPair';

-- == 2027-01-01: the client's recycler follows the server's
--
-- Needed if the client reads the hotel's external variables: its recycler then shows the slots and the
-- cost of Turbo:Catalog:Recycler, which is what a recycle is held to, whatever it was told before.
UPDATE `gamedata_variables` SET `setting_path` = 'Turbo:Catalog:Recycler:NumberOfSlots'
WHERE `variable_key` = 'recycler.number_of_slots' AND `setting_path` IS NULL;
UPDATE `gamedata_variables` SET `setting_path` = 'Turbo:Catalog:Recycler:DucketCost'
WHERE `variable_key` = 'recycler.ducket_cost' AND `setting_path` IS NULL;
INSERT INTO `gamedata_variables` (`variable_key`, `value`, `setting_path`, `created_at`)
SELECT `seed`.*, CURRENT_TIMESTAMP FROM (
    SELECT 'recycler.number_of_slots' AS `variable_key`, '8' AS `value`,
        'Turbo:Catalog:Recycler:NumberOfSlots' AS `setting_path`
    UNION ALL SELECT 'recycler.ducket_cost', '10', 'Turbo:Catalog:Recycler:DucketCost'
) AS `seed`
WHERE NOT EXISTS (
    SELECT 1 FROM `gamedata_variables` AS `had` WHERE `had`.`variable_key` = `seed`.`variable_key`
);
