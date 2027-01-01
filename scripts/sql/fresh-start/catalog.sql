-- The catalog's root page. The rest of the shop, club memberships included, is made or imported in the
-- panel (docs/first-hotel.md, "The catalog").
--
-- Needed: every page hangs under the root, so without it the catalog can take no page.
--
-- How to run it: docs/database.md, "A new hotel's rows". It fills only an empty table, so it can be
-- run again and never brings back a row staff removed.

-- display 2 puts it in both catalogs, the normal one and the Builders Club's.
INSERT INTO `catalog_pages` (
    `id`, `parent_id`, `localization`, `name`, `sort_order`, `display`, `icon`, `layout`, `folder_only`,
    `min_rank`, `safe_from_imports`, `created_at`
)
SELECT `seed`.*, 0, 2, 0, 'default_3x3', 0, 1, 0, CURRENT_TIMESTAMP FROM (
    SELECT 1 AS `id`, NULL AS `parent_id`, 'Catalog' AS `localization`, 'root' AS `name`
) AS `seed`
WHERE NOT EXISTS (SELECT 1 FROM `catalog_pages`);
