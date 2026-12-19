-- V012_WeightUnit.sql
-- The unit a book's weight is in, as a fixed code ("oz", "lb", "g", "kg"), never a word. A weight from before it
-- keeps no unit, as nothing said which it was.

ALTER TABLE `Book` ADD COLUMN `WeightUnit` VARCHAR(255) NULL;
