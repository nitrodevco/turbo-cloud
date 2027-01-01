-- The topics a player picks from when they call for help or report someone.
--
-- Needed for reports: without them the window has nothing to pick.
--
-- How to run it: docs/database.md, "A new hotel's rows". It fills only an empty table, so it can be
-- run again and never brings back a row staff removed.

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
