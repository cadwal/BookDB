-- V005_OnePrimaryImage.sql
-- A book has at most one primary image, held by a partial unique index. Where a book has several, the one kept is
-- the front cover (type 0) with the lowest DisplayOrder, then the lowest id; the others stay as ordinary images.
-- PrimaryImageRule applies the same order where the restore and the library move insert rows.
--
-- Rewrites rows, so it is one transaction of its own, all or nothing: DbUp opens none here.

BEGIN;

UPDATE BookImage SET IsPrimary = 0
WHERE IsPrimary <> 0
  AND BookImageId <> (
      SELECT keeper.BookImageId FROM BookImage keeper
      WHERE keeper.BookId = BookImage.BookId AND keeper.IsPrimary <> 0
      ORDER BY CASE WHEN keeper.BookImageTypeId = 0 THEN 0 ELSE 1 END, keeper.DisplayOrder, keeper.BookImageId
      LIMIT 1);

CREATE UNIQUE INDEX UX_BookImage_Primary ON BookImage (BookId) WHERE IsPrimary <> 0;

COMMIT;
