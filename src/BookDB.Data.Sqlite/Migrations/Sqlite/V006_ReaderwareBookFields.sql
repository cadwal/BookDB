-- V006_ReaderwareBookFields.sql
-- The book fields Readerware keeps that BookDB had no place for: the raw barcode, the user's own number, the
-- condition of the cover (a Condition, like the book's own), and the sale: price with its ISO 4217 currency, date,
-- and whether a buyer is waiting.
--
-- One transaction, so a failure part way does not leave some of the columns behind for the next start to trip on.

BEGIN;

ALTER TABLE Book ADD COLUMN Barcode           TEXT     NULL;
ALTER TABLE Book ADD COLUMN UserNumber        TEXT     NULL;
ALTER TABLE Book ADD COLUMN CoverConditionId  INTEGER  NULL REFERENCES Condition(ConditionId);
ALTER TABLE Book ADD COLUMN SalePrice         REAL     NULL;
ALTER TABLE Book ADD COLUMN SalePriceCurrency TEXT     NULL;
ALTER TABLE Book ADD COLUMN SaleDate          DATETIME NULL;
ALTER TABLE Book ADD COLUMN BuyerWaiting      INTEGER  NOT NULL DEFAULT 0;

COMMIT;
