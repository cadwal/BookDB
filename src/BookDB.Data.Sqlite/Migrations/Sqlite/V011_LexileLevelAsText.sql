-- V011_LexileLevelAsText.sql
-- A Lexile level is text, as Readerware writes it ("710L", "AD590L"). A number from before keeps its digits and is
-- not given an "L". SQLite cannot change a column's type, so the text goes into a new column that takes the old
-- one's name; no index, trigger or view names the column.

BEGIN;

ALTER TABLE Book ADD COLUMN LexileLevelText TEXT NULL;
UPDATE Book SET LexileLevelText = CAST(LexileLevel AS TEXT) WHERE LexileLevel IS NOT NULL;
ALTER TABLE Book DROP COLUMN LexileLevel;
ALTER TABLE Book RENAME COLUMN LexileLevelText TO LexileLevel;

COMMIT;
