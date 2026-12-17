-- Backfill module_code for notification rows created before the column existed.
-- Derives the module from the template_code prefix; falls back to 'platform'.
UPDATE platform.notifications
SET module_code = CASE
    WHEN template_code LIKE 'cash.%' OR template_code LIKE 'cash_%' THEN 'cash'
    WHEN template_code LIKE 'cost.%' OR template_code LIKE 'cost_%' THEN 'cost'
    ELSE 'platform'
END
WHERE module_code IS NULL;
