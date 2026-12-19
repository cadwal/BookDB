-- V008_RemoveEmptyVolumes.sql
-- Readerware gives every book a default volume of untitled, empty chapters, and the import before 4.2 brought them
-- all across. Only a real volume stays: one with a title, or with a real chapter, which carries a title, a person, a
-- rating, favourite, a read count, comments or a link. A real volume keeps its empty chapters, since their numbering
-- is the structure the user built. Text counts when it is not NULL and not ''.
--
-- The chapters go first and by name: SQLite cascades only on a connection with foreign keys on, and the upgrade's
-- connection does not ask for them. A chapter with a person is real, so no BookChapterContributor row belongs to one
-- that goes.
--
-- Rewrites rows, so it is one transaction of its own, all or nothing: DbUp opens none here.

BEGIN;

CREATE TEMP TABLE EmptyVolume AS
SELECT volume.BookVolumeId FROM BookVolume volume
WHERE COALESCE(volume.Title, '') = ''
  AND NOT EXISTS (
      SELECT 1 FROM BookChapter chapter
      WHERE chapter.BookVolumeId = volume.BookVolumeId
        AND (COALESCE(chapter.Title, '') <> ''
             OR chapter.RatingId IS NOT NULL
             OR chapter.Favorite <> 0
             OR chapter.ReadCount > 0
             OR COALESCE(chapter.Comments, '') <> ''
             OR COALESCE(chapter.MediaLink, '') <> ''
             OR EXISTS (SELECT 1 FROM BookChapterContributor contributor
                        WHERE contributor.BookChapterId = chapter.BookChapterId)));

DELETE FROM BookChapter WHERE BookVolumeId IN (SELECT BookVolumeId FROM EmptyVolume);
DELETE FROM BookVolume  WHERE BookVolumeId IN (SELECT BookVolumeId FROM EmptyVolume);

DROP TABLE EmptyVolume;

COMMIT;
