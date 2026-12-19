-- V009_LexileLevelAsText.sql
-- A Lexile level is text, as Readerware writes it ("710L", "AD590L"). A number from before keeps its digits and is
-- not given an "L".

ALTER TABLE "Book" ALTER COLUMN "LexileLevel" TYPE text USING "LexileLevel"::text;
