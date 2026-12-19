-- V007_ChapterContents.sql
-- What Readerware keeps for a chapter: its title, rating, favourite, read count, comments and link. A chapter's
-- people (author, illustrator, translator, editor) are rows of the library's own Person table with their role, as a
-- book's are, so the same person is never kept twice.
--
-- Re-runnable, since MySQL commits DDL on its own and DbUp runs a script that failed partway again from the top: the
-- table is created only if missing, and the ALTER, one statement that adds the columns and their key together, is last.

CREATE TABLE IF NOT EXISTS `BookChapterContributor` (
    `BookChapterContributorId` INT NOT NULL AUTO_INCREMENT,
    `BookChapterId`            INT NOT NULL,
    `PersonId`                 INT NOT NULL,
    `ContributorRoleId`        INT NOT NULL,
    PRIMARY KEY (`BookChapterContributorId`),
    KEY `IX_BookChapterContributor_BookChapterId`     (`BookChapterId`),
    KEY `IX_BookChapterContributor_PersonId`          (`PersonId`),
    KEY `IX_BookChapterContributor_ContributorRoleId` (`ContributorRoleId`),
    CONSTRAINT `FK_BookChapterContributor_BookChapter`     FOREIGN KEY (`BookChapterId`)     REFERENCES `BookChapter`(`BookChapterId`) ON DELETE CASCADE,
    CONSTRAINT `FK_BookChapterContributor_Person`          FOREIGN KEY (`PersonId`)          REFERENCES `Person`(`PersonId`),
    CONSTRAINT `FK_BookChapterContributor_ContributorRole` FOREIGN KEY (`ContributorRoleId`) REFERENCES `ContributorRole`(`ContributorRoleId`)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_unicode_ci;

ALTER TABLE `BookChapter`
    ADD COLUMN `Title`     TEXT          NULL,
    ADD COLUMN `RatingId`  INT           NULL,
    ADD COLUMN `Favorite`  TINYINT(1)    NOT NULL DEFAULT 0,
    ADD COLUMN `ReadCount` INT           NOT NULL DEFAULT 0,
    ADD COLUMN `Comments`  TEXT          NULL,
    ADD COLUMN `MediaLink` VARCHAR(2048) NULL,
    ADD CONSTRAINT `FK_BookChapter_Rating` FOREIGN KEY (`RatingId`) REFERENCES `Rating`(`RatingId`);
