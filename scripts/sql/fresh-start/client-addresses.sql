-- What the client takes from this server: where the hotel's own gamedata files are, and what the
-- recycler asks for.
--
-- Needed by a client that reads the hotel's external variables (docs/gamedata.md).
--
-- How to run it: docs/database.md, "A new hotel's rows". It fills only an empty table, so it can be
-- run again and never brings back a row staff removed.

-- The client's addresses of the hotel's own gamedata files. Each follows its file (linked_file); the
-- value here is what is sent while Turbo:Gamedata:PublicUrl is empty. The recycler's two follow the
-- server's settings (setting_path), which refuse a recycle of another number of furni.
INSERT INTO `gamedata_variables` (`variable_key`, `value`, `linked_file`, `setting_path`, `created_at`)
SELECT `seed`.*, CURRENT_TIMESTAMP FROM (
    SELECT 'furnituredata.url' AS `variable_key`, '"/gamedata/furnidata_json/0"' AS `value`,
        'furnidata_json' AS `linked_file`, NULL AS `setting_path`
    UNION ALL SELECT 'productdata.url', '"/gamedata/productdata_json/0"', 'productdata_json', NULL
    UNION ALL SELECT 'gamedata.urls.externalTexts', '"/gamedata/external_flash_texts/0"', 'external_flash_texts', NULL
    UNION ALL SELECT 'figuredata.url', '"/gamedata/figuredata_json/0"', 'figuredata_json', NULL
    UNION ALL SELECT 'figuremap.url', '"/gamedata/figuremap_json/0"', 'figuremap_json', NULL
    UNION ALL SELECT 'effectmap.url', '"/gamedata/effectmap_json/0"', 'effectmap_json', NULL
    UNION ALL SELECT 'recycler.number_of_slots', '8', NULL, 'Turbo:Catalog:Recycler:NumberOfSlots'
    UNION ALL SELECT 'recycler.ducket_cost', '10', NULL, 'Turbo:Catalog:Recycler:DucketCost'
) AS `seed`
WHERE NOT EXISTS (SELECT 1 FROM `gamedata_variables`);
