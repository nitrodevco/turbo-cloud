-- The recycler's prize table: five levels of Habbo's Eco furni. Optional: without it the recycler is
-- closed until staff enter levels of the hotel's own.
--
-- How to run it: docs/database.md, "A new hotel's rows". It fills only an empty table, so it can be
-- run again and never brings back a row staff removed.

-- Habbo's client holds no table of its own, so this is one to start from and no record of Habbo's odds.
-- A prize is given once the hotel has a furni of its classname, so this can go in before Habbo's furni.
-- The prizes go in before their levels, since they ask whether the table of the levels is still empty: a
-- hotel with levels of its own gets no furni added to them.
INSERT INTO `recycler_prizes` (`level`, `furni`, `created_at`)
SELECT `seed`.*, CURRENT_TIMESTAMP FROM (
    SELECT 1 AS `level`, 'eco_fruits1' AS `furni`
    UNION ALL SELECT 1, 'eco_fruits2' UNION ALL SELECT 1, 'eco_fruits3' UNION ALL SELECT 1, 'eco_mush1'
    UNION ALL SELECT 1, 'eco_mush2' UNION ALL SELECT 2, 'eco_chair1' UNION ALL SELECT 2, 'eco_chair2'
    UNION ALL SELECT 2, 'eco_chair3' UNION ALL SELECT 2, 'eco_lamp1' UNION ALL SELECT 2, 'eco_lamp2'
    UNION ALL SELECT 2, 'eco_lamp3' UNION ALL SELECT 2, 'eco_light1' UNION ALL SELECT 2, 'eco_light2'
    UNION ALL SELECT 2, 'eco_light3' UNION ALL SELECT 3, 'eco_table1' UNION ALL SELECT 3, 'eco_table2'
    UNION ALL SELECT 3, 'eco_table3' UNION ALL SELECT 3, 'eco_curtains1'
    UNION ALL SELECT 3, 'eco_curtains2' UNION ALL SELECT 3, 'eco_curtains3'
    UNION ALL SELECT 4, 'eco_sofa1' UNION ALL SELECT 4, 'eco_sofa2' UNION ALL SELECT 4, 'eco_sofa3'
    UNION ALL SELECT 5, 'eco_tree1' UNION ALL SELECT 5, 'eco_tree2'
) AS `seed`
WHERE NOT EXISTS (SELECT 1 FROM `recycler_levels`)
    AND NOT EXISTS (SELECT 1 FROM `recycler_prizes`);

-- The levels, 1 the most common. A recycle gives a prize of a level one time in its odds, asked from the
-- highest level down; the lowest takes the rest.
INSERT INTO `recycler_levels` (`level`, `odds`, `created_at`)
SELECT `seed`.*, CURRENT_TIMESTAMP FROM (
    SELECT 1 AS `level`, 1 AS `odds`
    UNION ALL SELECT 2, 5 UNION ALL SELECT 3, 40 UNION ALL SELECT 4, 200 UNION ALL SELECT 5, 2000
) AS `seed`
WHERE NOT EXISTS (SELECT 1 FROM `recycler_levels`);
