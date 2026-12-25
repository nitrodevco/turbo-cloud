-- Currencies: credits, duckets and diamonds.
--
-- Needed: without them the purse shows zero and nothing can be paid for.
--
-- How to run it: docs/database.md, "A new hotel's rows". It fills only an empty table, so it can be
-- run again and never brings back a row staff removed.

-- The three currencies the client always draws in the purse. type 1 is credits, 4 activity points.
INSERT INTO `currency_types` (`id`, `name`, `type`, `activity_point_type`, `enabled`, `created_at`)
SELECT `seed`.*, 1, CURRENT_TIMESTAMP FROM (
    SELECT 1 AS `id`, 'credits' AS `name`, 1 AS `type`, NULL AS `activity_point_type`
    UNION ALL SELECT 2, 'duckets', 4, 0
    UNION ALL SELECT 3, 'diamonds', 4, 5
) AS `seed`
WHERE NOT EXISTS (SELECT 1 FROM `currency_types`);
