-- Habbo's reward tracks, with their tasks and prizes. Optional: without them there are none to follow.
--
-- How to run it: docs/database.md, "A new hotel's rows". It fills only an empty table, so it can be
-- run again and never brings back a row staff removed.

-- Rows that belong to others go in before them, since each asks whether the table of the others is
-- still empty, so foreign keys are not checked until the end.
SET FOREIGN_KEY_CHECKS = 0;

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

SET FOREIGN_KEY_CHECKS = 1;
