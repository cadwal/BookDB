-- V005_ReaderwareBookFields.sql
-- The book fields Readerware keeps that BookDB had no place for: the raw barcode, the user's own number, the
-- condition of the cover (a Condition, like the book's own), and the sale: price with its ISO 4217 currency, date,
-- and whether a buyer is waiting.
--
-- One ALTER, so the columns and their key arrive together or not at all: MySQL commits DDL on its own, and DbUp runs a
-- script that failed partway again from the top. A conditional ALTER would need a stored procedure, and so the CREATE
-- ROUTINE privilege, which a user's own server account need not have.

ALTER TABLE `Book`
    ADD COLUMN `Barcode`           VARCHAR(255)  NULL,
    ADD COLUMN `UserNumber`        VARCHAR(255)  NULL,
    ADD COLUMN `CoverConditionId`  INT           NULL,
    ADD COLUMN `SalePrice`         DECIMAL(18,2) NULL,
    ADD COLUMN `SalePriceCurrency` VARCHAR(255)  NULL,
    ADD COLUMN `SaleDate`          DATETIME(6)   NULL,
    ADD COLUMN `BuyerWaiting`      TINYINT(1)    NOT NULL DEFAULT 0,
    ADD CONSTRAINT `FK_Book_CoverCondition` FOREIGN KEY (`CoverConditionId`) REFERENCES `Condition`(`ConditionId`);
