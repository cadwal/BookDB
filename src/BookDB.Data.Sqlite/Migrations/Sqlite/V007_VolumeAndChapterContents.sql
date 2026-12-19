-- V007_VolumeAndChapterContents.sql
-- What Readerware keeps for a volume and a chapter: the volume's title, and the chapter's title, rating, favourite,
-- read count, comments and link. A chapter's people (author, illustrator, translator, editor) are rows of the
-- library's own Person table with their role, as a book's are, so the same person is never kept twice.
--
-- One transaction, so a failure part way does not leave some of the columns behind for the next start to trip on.

BEGIN;

ALTER TABLE BookVolume  ADD COLUMN Title     TEXT    NULL;

ALTER TABLE BookChapter ADD COLUMN Title     TEXT    NULL;
ALTER TABLE BookChapter ADD COLUMN RatingId  INTEGER NULL REFERENCES Rating(RatingId);
ALTER TABLE BookChapter ADD COLUMN Favorite  INTEGER NOT NULL DEFAULT 0;
ALTER TABLE BookChapter ADD COLUMN ReadCount INTEGER NOT NULL DEFAULT 0;
ALTER TABLE BookChapter ADD COLUMN Comments  TEXT    NULL;
ALTER TABLE BookChapter ADD COLUMN MediaLink TEXT    NULL;

CREATE TABLE BookChapterContributor (
    BookChapterContributorId INTEGER PRIMARY KEY AUTOINCREMENT,
    BookChapterId            INTEGER NOT NULL REFERENCES BookChapter(BookChapterId) ON DELETE CASCADE,
    PersonId                 INTEGER NOT NULL REFERENCES Person(PersonId),
    ContributorRoleId        INTEGER NOT NULL REFERENCES ContributorRole(ContributorRoleId)
);

CREATE INDEX IX_BookChapterContributor_BookChapterId ON BookChapterContributor(BookChapterId);
CREATE INDEX IX_BookChapterContributor_PersonId      ON BookChapterContributor(PersonId);

COMMIT;
