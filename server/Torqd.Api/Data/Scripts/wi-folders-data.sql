-- Work instruction folders. Run by hand AFTER the WorkInstructionFolders migration is applied.
-- Do not run this as part of deploy, and do not run it until you mean to file the work instructions that are already here.
--
-- What this script does:
--   1. Creates three top-level folders, with these names exactly:
--        RPN_Work_Instructions
--        Test_Methods
--        TST _Work_Instructions
--      (there is a space between TST and the underscore).
--   2. Puts every work instruction that currently has no folder into TST _Work_Instructions.
--      That is the set already in TORQ'D (21 when this was written). It sets only FolderId.
--      It does not change numbers, titles, statuses, revisions, files, or any other column.
--
-- It stops, and changes nothing, if the number of work instructions with no folder is not 21.
-- If you already moved some by hand, or more have been added with no folder, fix that first
-- and only then change the expected count below.
--
-- What this script does not do:
--   The four new drafts (1 file in RPN_Work_Instructions, 3 in Test_Methods) are not inserted here.
--   Their bytes live in object storage, not in Postgres, so SQL cannot give each one its own copy.
--   After this script, add them from the Work instructions page (see the steps under the transaction).
--   A file whose name is already a work instruction number is skipped by Import and is not renamed.

BEGIN;

DO $$
DECLARE n int;
BEGIN
  SELECT count(*) INTO n FROM work_instructions WHERE "FolderId" IS NULL;
  IF n <> 21 THEN
    RAISE EXCEPTION 'Expected 21 work instructions with no folder, found %. Nothing was changed.', n;
  END IF;
END $$;

INSERT INTO work_instruction_folders ("Id", "ParentId", "Name", "NameKey", "CreatedAt", "CreatedByName")
SELECT gen_random_uuid(), NULL, v.name, lower(v.name), now(), 'Data step'
FROM (VALUES
  ('RPN_Work_Instructions'),
  ('Test_Methods'),
  ('TST _Work_Instructions')
) AS v(name)
WHERE NOT EXISTS (
  SELECT 1 FROM work_instruction_folders f
  WHERE f."ParentId" IS NULL AND f."NameKey" = lower(v.name)
);

-- If a folder with that name already exists but the letters differ in case, make the stored name exact.
-- This changes the folder name only, never a work instruction.
UPDATE work_instruction_folders f
SET "Name" = v.name, "NameKey" = lower(v.name)
FROM (VALUES
  ('RPN_Work_Instructions'),
  ('Test_Methods'),
  ('TST _Work_Instructions')
) AS v(name)
WHERE f."ParentId" IS NULL AND f."NameKey" = lower(v.name) AND f."Name" IS DISTINCT FROM v.name;

UPDATE work_instructions w
SET "FolderId" = f."Id"
FROM work_instruction_folders f
WHERE f."ParentId" IS NULL
  AND f."Name" = 'TST _Work_Instructions'
  AND w."FolderId" IS NULL;

COMMIT;

-- Read-only check, safe to run on its own. Lists the Files copies that become the four new drafts.
-- Expect 1 row in RPN_Work_Instructions and 3 in Test_Methods.
-- SELECT child."Name" AS folder, f."Name" AS file_name
-- FROM folders iso
-- JOIN folders proc ON proc."ParentId" = iso."Id" AND proc."NameKey" = '02_procedures'
-- JOIN folders child ON child."ParentId" = proc."Id"
--   AND child."Name" IN ('RPN_Work_Instructions', 'Test_Methods')
-- JOIN files f ON f."FolderId" = child."Id" AND f."Scope" = 'files' AND f."ArchivedAt" IS NULL
-- WHERE iso."NameKey" = 'iso compliance documents'
-- ORDER BY child."Name", f."Name";

-- Admin steps for the four new drafts, after the transaction above:
--   1. In Files, open ISO Compliance documents / 02_Procedures / RPN_Work_Instructions and download its file.
--   2. In Engineering → Work instructions, open RPN_Work_Instructions and use Import file on that download.
--      It becomes a Draft. Number and title are the file name without the extension. Revision stays blank.
--      The file is stored as its own copy. An existing number is skipped and is not renamed.
--   3. Do the same for each of the three files in
--      ISO Compliance documents / 02_Procedures / Test_Methods, with Test_Methods open.
