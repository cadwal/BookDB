-- V015_AmountsKeepTheirDecimals.sql
-- An amount keeps the decimals it was given, as on SQLite and PostgreSQL: prices were rounded to two and weights to
-- three, so 1.250 Bahraini dinar or a weight in grams lost its last digits. MySQL has no decimal without a fixed
-- scale; ten is more than any currency or scale gives, and 18 digits before the point are two more than before, so
-- no stored value is out of range.

ALTER TABLE `Book`
    MODIFY COLUMN `PurchasePrice`          DECIMAL(28,10) NULL,
    MODIFY COLUMN `ListPrice`              DECIMAL(28,10) NULL,
    MODIFY COLUMN `SalePrice`              DECIMAL(28,10) NULL,
    MODIFY COLUMN `Weight`                 DECIMAL(28,10) NULL,
    MODIFY COLUMN `ItemValue`              DECIMAL(28,10) NULL,
    MODIFY COLUMN `AmazonNewValue`         DECIMAL(28,10) NULL,
    MODIFY COLUMN `AmazonUsedValue`        DECIMAL(28,10) NULL,
    MODIFY COLUMN `AmazonCollectibleValue` DECIMAL(28,10) NULL;
