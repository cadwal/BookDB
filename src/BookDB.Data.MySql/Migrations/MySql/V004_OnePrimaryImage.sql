-- V004_OnePrimaryImage.sql
-- A book has at most one primary image. MySQL has no filtered index, so a generated column holds the BookId of a
-- primary image and NULL otherwise, and the unique key sits on it, as IsbnUnique does for the ISBN. Where a book has
-- several primaries, the one kept is the front cover (type 0) with the lowest DisplayOrder, then the lowest id.
-- PrimaryImageRule applies the same order where the restore and the library move insert rows.
--
-- Re-runnable, since MySQL commits DDL on its own and DbUp runs a script that failed partway again from the top: the
-- update finds nothing left on a second run, and the ALTER, one statement that adds the column and its key together,
-- is last. A conditional ALTER would need a stored procedure,
-- and so the CREATE ROUTINE privilege, which a user's own server account need not have.

UPDATE `BookImage` AS image
JOIN (
    SELECT ranked.`BookImageId` FROM (
        SELECT `BookImageId`,
               ROW_NUMBER() OVER (
                   PARTITION BY `BookId`
                   ORDER BY (`BookImageTypeId` <> 0), `DisplayOrder`, `BookImageId`) AS `Position`
        FROM `BookImage`
        WHERE `IsPrimary` <> 0
    ) AS ranked
    WHERE ranked.`Position` > 1
) AS extra ON extra.`BookImageId` = image.`BookImageId`
SET image.`IsPrimary` = 0;

ALTER TABLE `BookImage`
    ADD COLUMN `PrimaryBookId` INT GENERATED ALWAYS AS (IF(`IsPrimary` <> 0, `BookId`, NULL)) VIRTUAL,
    ADD UNIQUE KEY `UX_BookImage_Primary` (`PrimaryBookId`);
