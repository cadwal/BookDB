-- V004_ReaderwareBookFields.sql
-- The book fields Readerware keeps that BookDB had no place for: the raw barcode, the user's own number, the
-- condition of the cover (a Condition, like the book's own), and the sale: price with its ISO 4217 currency, date,
-- and whether a buyer is waiting.

ALTER TABLE "Book"
    ADD COLUMN "Barcode"           text    NULL,
    ADD COLUMN "UserNumber"        text    NULL,
    ADD COLUMN "CoverConditionId"  integer NULL REFERENCES "Condition"("ConditionId"),
    ADD COLUMN "SalePrice"         numeric NULL,
    ADD COLUMN "SalePriceCurrency" text    NULL,
    ADD COLUMN "SaleDate"          timestamp without time zone NULL,
    ADD COLUMN "BuyerWaiting"      boolean NOT NULL DEFAULT false;
