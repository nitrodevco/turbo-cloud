-- The navigator: its tabs, and the categories a room or an event is filed under.
--
-- Needed: without them the navigator opens with no tabs, and a room has no category to go in.
--
-- How to run it: docs/database.md, "A new hotel's rows". It fills only an empty table, so it can be
-- run again and never brings back a row staff removed.

-- The four tabs Habbo's client knows, in its order: Public, All Rooms, Events, My World.
INSERT INTO `navigator_top_level_contexts` (`search_code`, `order_num`, `visible`, `created_at`)
SELECT `seed`.*, 1, CURRENT_TIMESTAMP FROM (
    SELECT 'official_view' AS `search_code`, 1 AS `order_num`
    UNION ALL SELECT 'hotel_view', 2
    UNION ALL SELECT 'roomads_view', 3
    UNION ALL SELECT 'myworld_view', 4
) AS `seed`
WHERE NOT EXISTS (SELECT 1 FROM `navigator_top_level_contexts`);

-- The room categories, as Habbo sends them (hhus, 2026-12-25): ids, names, order and the six hidden ones.
-- The client titles one with a global_category by its navigator.flatcategory.global.<key> text, any other
-- by its name. 9 is the one Habbo files Builders Club rooms under by itself, which nothing here does.
INSERT INTO `navigator_flatcats` (
    `id`, `name`, `global_category`, `visible`, `automatic`, `automatic_category`, `order_num`, `staff_only`,
    `min_rank`, `created_at`
)
SELECT `seed`.*, 0, 1, CURRENT_TIMESTAMP FROM (
    SELECT 12 AS `id`, 'Global Chat & Discussion' AS `name`, 'CHAT' AS `global_category`,
        1 AS `visible`, 0 AS `automatic`, 'NONE' AS `automatic_category`, 1 AS `order_num`
    UNION ALL SELECT 3, 'global games', 'GAMES', 1, 0, 'NONE', 2
    UNION ALL SELECT 10, 'global personal space', 'PERSONAL', 1, 0, 'NONE', 3
    UNION ALL SELECT 14, 'Trading', NULL, 1, 0, 'NONE', 4
    UNION ALL SELECT 11, 'GLOBAL BUILDING AND DECORATION', 'BUILDING', 1, 0, 'NONE', 5
    UNION ALL SELECT 16, 'Agencies', NULL, 1, 0, 'NONE', 6
    UNION ALL SELECT 17, 'Role Playing', NULL, 1, 0, 'NONE', 7
    UNION ALL SELECT 2, 'global party', 'PARTY', 1, 0, 'NONE', 8
    UNION ALL SELECT 5, 'global fansite', 'FANSITE', 1, 0, 'NONE', 9
    UNION ALL SELECT 6, 'global help', 'HELP', 1, 0, 'NONE', 10
    UNION ALL SELECT 15, 'Habbo Life', NULL, 0, 0, 'NONE', 11
    UNION ALL SELECT 13, 'TRADING', NULL, 0, 0, 'NONE', 12
    UNION ALL SELECT 1, 'global official', 'OFFICIAL', 0, 0, 'NONE', 13
    UNION ALL SELECT 4, 'global trade', 'TRADE', 0, 0, 'NONE', 14
    UNION ALL SELECT 7, 'global reviews', 'REVIEWS', 0, 0, 'NONE', 15
    UNION ALL SELECT 8, 'global bc', 'BC', 0, 0, 'NONE', 16
    UNION ALL SELECT 9, 'global personal space', 'PERSONAL', 1, 1, 'BC', 17
) AS `seed`
WHERE NOT EXISTS (SELECT 1 FROM `navigator_flatcats`);

-- The event categories, as Habbo sends them (hhus, 2026-12-25). The client titles each by its id
-- (navigator.searchcode.title.eventcategory__<id>), so a renumbered one gets another's title.
INSERT INTO `navigator_eventcats` (`id`, `name`, `visible`, `created_at`)
SELECT `seed`.*, CURRENT_TIMESTAMP FROM (
    SELECT 1 AS `id`, 'Hottest Events' AS `name`, 0 AS `visible`
    UNION ALL SELECT 2, 'Parties & Music', 1
    UNION ALL SELECT 3, 'Role Play', 1
    UNION ALL SELECT 4, 'Help Desk', 1
    UNION ALL SELECT 5, 'Trading', 1
    UNION ALL SELECT 6, 'Games', 1
    UNION ALL SELECT 7, 'Debates & Discussions', 1
    UNION ALL SELECT 8, 'Grand Openings', 1
    UNION ALL SELECT 9, 'Friending', 1
    UNION ALL SELECT 10, 'Jobs', 1
    UNION ALL SELECT 11, 'Group Events', 1
) AS `seed`
WHERE NOT EXISTS (SELECT 1 FROM `navigator_eventcats`);

-- The staff picks (kind 1) as a hidden category of the navigator's Public tab: Habbo shows none there.
INSERT INTO `navigator_public_categories` (
    `name`, `order_num`, `force_closed`, `view_mode`, `visible`, `kind`, `created_at`
)
SELECT '', 0, 0, 1, 0, 1, CURRENT_TIMESTAMP
FROM (SELECT 1) AS `seed`
WHERE NOT EXISTS (SELECT 1 FROM `navigator_public_categories`);
