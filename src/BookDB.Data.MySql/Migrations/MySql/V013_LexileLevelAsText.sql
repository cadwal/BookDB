-- V013_LexileLevelAsText.sql
-- A Lexile level is text, as Readerware writes it ("710L", "AD590L"). A number from before keeps its digits and is
-- not given an "L". Re-running it changes nothing.

ALTER TABLE `Book` MODIFY COLUMN `LexileLevel` VARCHAR(255) NULL;
