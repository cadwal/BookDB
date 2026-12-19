-- V007_SearchPeopleSeriesPublishers.sql
-- Quick search finds a book through its people, its series and its publisher. Each table gets a generated
-- "SearchVector" over its own row, with the same 'simple' configuration as "Book"'s, and a GIN index. A generated
-- column is computed for the rows already in the library when it is added, and follows every write after. A person is
-- indexed on every column a reader might remember them by: name, sort name, bio, birth and death place, website.

ALTER TABLE "Person" ADD COLUMN "SearchVector" tsvector GENERATED ALWAYS AS (
    to_tsvector('simple',
        coalesce("DisplayName", '') || ' ' ||
        coalesce("SortName", '')    || ' ' ||
        coalesce("Bio", '')         || ' ' ||
        coalesce("BirthPlace", '')  || ' ' ||
        coalesce("DeathPlace", '')  || ' ' ||
        coalesce("Website", ''))) STORED;

ALTER TABLE "Series" ADD COLUMN "SearchVector" tsvector GENERATED ALWAYS AS (
    to_tsvector('simple', coalesce("Name", ''))) STORED;

ALTER TABLE "Publisher" ADD COLUMN "SearchVector" tsvector GENERATED ALWAYS AS (
    to_tsvector('simple', coalesce("Name", ''))) STORED;

CREATE INDEX "IX_Person_SearchVector" ON "Person" USING GIN ("SearchVector");
CREATE INDEX "IX_Series_SearchVector" ON "Series" USING GIN ("SearchVector");
CREATE INDEX "IX_Publisher_SearchVector" ON "Publisher" USING GIN ("SearchVector");
