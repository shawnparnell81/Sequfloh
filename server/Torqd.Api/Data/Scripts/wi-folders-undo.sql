-- Undo for wi-folders-data.sql. Run by hand. Do not run this as part of deploy.
--
-- Puts every work instruction that sits in TST _Work_Instructions back to no folder.
-- That sets only FolderId. Numbers, titles, statuses, revisions and files stay as they are.
-- It does not delete any work instruction or any file.
--
-- Then it deletes RPN_Work_Instructions, Test_Methods and TST _Work_Instructions only when
-- nothing is left in them (no work instructions, no folder inside). If you imported the four
-- drafts into RPN_Work_Instructions and Test_Methods, those folders stay until you delete
-- those drafts in the app. This script will not delete them for you.

BEGIN;

UPDATE work_instructions w
SET "FolderId" = NULL
FROM work_instruction_folders f
WHERE w."FolderId" = f."Id"
  AND f."ParentId" IS NULL
  AND f."Name" = 'TST _Work_Instructions';

DELETE FROM work_instruction_folders f
WHERE f."ParentId" IS NULL
  AND f."Name" IN ('RPN_Work_Instructions', 'Test_Methods', 'TST _Work_Instructions')
  AND NOT EXISTS (SELECT 1 FROM work_instructions w WHERE w."FolderId" = f."Id")
  AND NOT EXISTS (SELECT 1 FROM work_instruction_folders c WHERE c."ParentId" = f."Id");

COMMIT;
