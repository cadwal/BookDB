-- V003_OnePrimaryImage.sql
-- A book has at most one primary image, held by a partial unique index. Where a book has several, the one kept is
-- the front cover (type 0) with the lowest DisplayOrder, then the lowest id; the others stay as ordinary images.
-- PrimaryImageRule applies the same order where the restore and the library move insert rows.

UPDATE "BookImage" AS image SET "IsPrimary" = false
WHERE image."IsPrimary"
  AND image."BookImageId" <> (
      SELECT keeper."BookImageId" FROM "BookImage" AS keeper
      WHERE keeper."BookId" = image."BookId" AND keeper."IsPrimary"
      ORDER BY (keeper."BookImageTypeId" <> 0), keeper."DisplayOrder", keeper."BookImageId"
      LIMIT 1);

CREATE UNIQUE INDEX "UX_BookImage_Primary" ON "BookImage" ("BookId") WHERE "IsPrimary";
