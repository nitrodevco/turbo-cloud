-- Habbo's quest campaigns and their quests. Optional: without them the quest window is empty.
--
-- How to run it: docs/database.md, "A new hotel's rows". It fills only an empty table, so it can be
-- run again and never brings back a row staff removed.

-- Rows that belong to others go in before them, since each asks whether the table of the others is
-- still empty, so foreign keys are not checked until the end.
SET FOREIGN_KEY_CHECKS = 0;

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

SET FOREIGN_KEY_CHECKS = 1;
