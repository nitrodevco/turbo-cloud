-- Where the client finds the hotel's own gamedata files.
--
-- Needed by a client that takes its addresses from the hotel's external variables
-- (docs/gamedata.md).
--
-- How to run it: docs/database.md, "A new hotel's rows". It fills only an empty table, so it can be
-- run again and never brings back a row staff removed.

-- The client's addresses of the hotel's own gamedata files. Each follows its file (linked_file); the
-- value here is what is sent while Turbo:Gamedata:PublicUrl is empty.
INSERT INTO `gamedata_variables` (`variable_key`, `value`, `linked_file`, `created_at`)
SELECT `seed`.*, CURRENT_TIMESTAMP FROM (
    SELECT 'furnituredata.url' AS `variable_key`, '"/gamedata/furnidata_json/0"' AS `value`,
        'furnidata_json' AS `linked_file`
    UNION ALL SELECT 'productdata.url', '"/gamedata/productdata_json/0"', 'productdata_json'
    UNION ALL SELECT 'gamedata.urls.externalTexts', '"/gamedata/external_flash_texts/0"', 'external_flash_texts'
    UNION ALL SELECT 'figuredata.url', '"/gamedata/figuredata_json/0"', 'figuredata_json'
    UNION ALL SELECT 'figuremap.url', '"/gamedata/figuremap_json/0"', 'figuremap_json'
    UNION ALL SELECT 'effectmap.url', '"/gamedata/effectmap_json/0"', 'effectmap_json'
) AS `seed`
WHERE NOT EXISTS (SELECT 1 FROM `gamedata_variables`);
