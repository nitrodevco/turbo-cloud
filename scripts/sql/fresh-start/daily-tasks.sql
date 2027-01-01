-- Habbo's daily tasks, four of them, one turned on. Optional: without them players are given none.
--
-- How to run it: docs/database.md, "A new hotel's rows". It fills only an empty table, so it can be
-- run again and never brings back a row staff removed.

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
