-- V008_RemoveEmptyVolumes.sql
-- Readerware gives every book a default volume of untitled, empty chapters, and the import before 4.2 brought them
-- all across. Only a real volume stays: one with a title, or with a real chapter, which carries a title, a person, a
-- rating, favourite, a read count, comments or a link. A real volume keeps its empty chapters, since their numbering
-- is the structure the user built. Text counts when it is not NULL and not ''. The chapters go with their volume by
-- the cascade.
--
-- Re-runnable, since DbUp runs a script that failed partway again from the top: a second run finds no empty volume left.

DELETE FROM `BookVolume`
WHERE COALESCE(`Title`, '') = ''
  AND NOT EXISTS (
      SELECT 1 FROM `BookChapter` AS chapter
      WHERE chapter.`BookVolumeId` = `BookVolume`.`BookVolumeId`
        AND (COALESCE(chapter.`Title`, '') <> ''
             OR chapter.`RatingId` IS NOT NULL
             OR chapter.`Favorite` <> 0
             OR chapter.`ReadCount` > 0
             OR COALESCE(chapter.`Comments`, '') <> ''
             OR COALESCE(chapter.`MediaLink`, '') <> ''
             OR EXISTS (SELECT 1 FROM `BookChapterContributor` AS contributor
                        WHERE contributor.`BookChapterId` = chapter.`BookChapterId`)));
