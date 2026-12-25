-- The bonus rare campaign in the hotel view. Optional: without it the hotel view shows none.
--
-- How to run it: docs/database.md, "A new hotel's rows". It fills only an empty table, so it can be
-- run again and never brings back a row staff removed.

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
