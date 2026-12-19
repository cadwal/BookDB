-- V004_OneDateForm.sql
-- Every date is stored as yyyy-MM-ddTHH:mm:ss.ffffffZ (SqliteModelCustomizer.DateFormat), fixed width so text
-- order is time order. Before this, EF wrote "yyyy-MM-dd HH:mm:ss" with zero to seven fraction digits and the
-- column defaults wrote "yyyy-MM-ddTHH:MM:SSZ"; both become the one form, the same instant, the fraction padded
-- or cut to six digits. The wall-clock is not shifted: it was UTC already. A value of no recognised shape is
-- left as it is, and the converter's lenient read still opens it.
--
-- Rewrites rows, so it is one transaction of its own, all or nothing: DbUp opens none here. The strftime defaults stay: changing a
-- default means rebuilding the table, and every writer goes through the converter.

BEGIN;

UPDATE Book SET Added = substr(Added, 1, 10) || 'T' || substr(Added, 12, 8) || '.'
    || substr(rtrim(CASE WHEN substr(Added, 20, 1) = '.' THEN substr(Added, 21) ELSE '' END, 'Z') || '000000', 1, 6) || 'Z'
WHERE Added GLOB '[0-9][0-9][0-9][0-9]-[0-9][0-9]-[0-9][0-9][ T][0-9][0-9]:[0-9][0-9]:[0-9][0-9]*';

UPDATE Book SET Updated = substr(Updated, 1, 10) || 'T' || substr(Updated, 12, 8) || '.'
    || substr(rtrim(CASE WHEN substr(Updated, 20, 1) = '.' THEN substr(Updated, 21) ELSE '' END, 'Z') || '000000', 1, 6) || 'Z'
WHERE Updated GLOB '[0-9][0-9][0-9][0-9]-[0-9][0-9]-[0-9][0-9][ T][0-9][0-9]:[0-9][0-9]:[0-9][0-9]*';

UPDATE Book SET PurchaseDate = substr(PurchaseDate, 1, 10) || 'T' || substr(PurchaseDate, 12, 8) || '.'
    || substr(rtrim(CASE WHEN substr(PurchaseDate, 20, 1) = '.' THEN substr(PurchaseDate, 21) ELSE '' END, 'Z') || '000000', 1, 6) || 'Z'
WHERE PurchaseDate GLOB '[0-9][0-9][0-9][0-9]-[0-9][0-9]-[0-9][0-9][ T][0-9][0-9]:[0-9][0-9]:[0-9][0-9]*';

UPDATE Book SET DateLastRead = substr(DateLastRead, 1, 10) || 'T' || substr(DateLastRead, 12, 8) || '.'
    || substr(rtrim(CASE WHEN substr(DateLastRead, 20, 1) = '.' THEN substr(DateLastRead, 21) ELSE '' END, 'Z') || '000000', 1, 6) || 'Z'
WHERE DateLastRead GLOB '[0-9][0-9][0-9][0-9]-[0-9][0-9]-[0-9][0-9][ T][0-9][0-9]:[0-9][0-9]:[0-9][0-9]*';

UPDATE Book SET ValuationDate = substr(ValuationDate, 1, 10) || 'T' || substr(ValuationDate, 12, 8) || '.'
    || substr(rtrim(CASE WHEN substr(ValuationDate, 20, 1) = '.' THEN substr(ValuationDate, 21) ELSE '' END, 'Z') || '000000', 1, 6) || 'Z'
WHERE ValuationDate GLOB '[0-9][0-9][0-9][0-9]-[0-9][0-9]-[0-9][0-9][ T][0-9][0-9]:[0-9][0-9]:[0-9][0-9]*';

UPDATE SavedSearch SET CreatedAt = substr(CreatedAt, 1, 10) || 'T' || substr(CreatedAt, 12, 8) || '.'
    || substr(rtrim(CASE WHEN substr(CreatedAt, 20, 1) = '.' THEN substr(CreatedAt, 21) ELSE '' END, 'Z') || '000000', 1, 6) || 'Z'
WHERE CreatedAt GLOB '[0-9][0-9][0-9][0-9]-[0-9][0-9]-[0-9][0-9][ T][0-9][0-9]:[0-9][0-9]:[0-9][0-9]*';

UPDATE BatchQueueItem SET CreatedAt = substr(CreatedAt, 1, 10) || 'T' || substr(CreatedAt, 12, 8) || '.'
    || substr(rtrim(CASE WHEN substr(CreatedAt, 20, 1) = '.' THEN substr(CreatedAt, 21) ELSE '' END, 'Z') || '000000', 1, 6) || 'Z'
WHERE CreatedAt GLOB '[0-9][0-9][0-9][0-9]-[0-9][0-9]-[0-9][0-9][ T][0-9][0-9]:[0-9][0-9]:[0-9][0-9]*';

UPDATE BatchQueueItem SET UpdatedAt = substr(UpdatedAt, 1, 10) || 'T' || substr(UpdatedAt, 12, 8) || '.'
    || substr(rtrim(CASE WHEN substr(UpdatedAt, 20, 1) = '.' THEN substr(UpdatedAt, 21) ELSE '' END, 'Z') || '000000', 1, 6) || 'Z'
WHERE UpdatedAt GLOB '[0-9][0-9][0-9][0-9]-[0-9][0-9]-[0-9][0-9][ T][0-9][0-9]:[0-9][0-9]:[0-9][0-9]*';

UPDATE BookImage SET Added = substr(Added, 1, 10) || 'T' || substr(Added, 12, 8) || '.'
    || substr(rtrim(CASE WHEN substr(Added, 20, 1) = '.' THEN substr(Added, 21) ELSE '' END, 'Z') || '000000', 1, 6) || 'Z'
WHERE Added GLOB '[0-9][0-9][0-9][0-9]-[0-9][0-9]-[0-9][0-9][ T][0-9][0-9]:[0-9][0-9]:[0-9][0-9]*';

UPDATE Loan SET LoanedDate = substr(LoanedDate, 1, 10) || 'T' || substr(LoanedDate, 12, 8) || '.'
    || substr(rtrim(CASE WHEN substr(LoanedDate, 20, 1) = '.' THEN substr(LoanedDate, 21) ELSE '' END, 'Z') || '000000', 1, 6) || 'Z'
WHERE LoanedDate GLOB '[0-9][0-9][0-9][0-9]-[0-9][0-9]-[0-9][0-9][ T][0-9][0-9]:[0-9][0-9]:[0-9][0-9]*';

UPDATE Loan SET DueDate = substr(DueDate, 1, 10) || 'T' || substr(DueDate, 12, 8) || '.'
    || substr(rtrim(CASE WHEN substr(DueDate, 20, 1) = '.' THEN substr(DueDate, 21) ELSE '' END, 'Z') || '000000', 1, 6) || 'Z'
WHERE DueDate GLOB '[0-9][0-9][0-9][0-9]-[0-9][0-9]-[0-9][0-9][ T][0-9][0-9]:[0-9][0-9]:[0-9][0-9]*';

UPDATE Loan SET ReturnedDate = substr(ReturnedDate, 1, 10) || 'T' || substr(ReturnedDate, 12, 8) || '.'
    || substr(rtrim(CASE WHEN substr(ReturnedDate, 20, 1) = '.' THEN substr(ReturnedDate, 21) ELSE '' END, 'Z') || '000000', 1, 6) || 'Z'
WHERE ReturnedDate GLOB '[0-9][0-9][0-9][0-9]-[0-9][0-9]-[0-9][0-9][ T][0-9][0-9]:[0-9][0-9]:[0-9][0-9]*';

UPDATE ClientSession SET StartedAt = substr(StartedAt, 1, 10) || 'T' || substr(StartedAt, 12, 8) || '.'
    || substr(rtrim(CASE WHEN substr(StartedAt, 20, 1) = '.' THEN substr(StartedAt, 21) ELSE '' END, 'Z') || '000000', 1, 6) || 'Z'
WHERE StartedAt GLOB '[0-9][0-9][0-9][0-9]-[0-9][0-9]-[0-9][0-9][ T][0-9][0-9]:[0-9][0-9]:[0-9][0-9]*';

UPDATE ClientSession SET LastSeenAt = substr(LastSeenAt, 1, 10) || 'T' || substr(LastSeenAt, 12, 8) || '.'
    || substr(rtrim(CASE WHEN substr(LastSeenAt, 20, 1) = '.' THEN substr(LastSeenAt, 21) ELSE '' END, 'Z') || '000000', 1, 6) || 'Z'
WHERE LastSeenAt GLOB '[0-9][0-9][0-9][0-9]-[0-9][0-9]-[0-9][0-9][ T][0-9][0-9]:[0-9][0-9]:[0-9][0-9]*';

UPDATE PersonCleanupIgnore SET CreatedAt = substr(CreatedAt, 1, 10) || 'T' || substr(CreatedAt, 12, 8) || '.'
    || substr(rtrim(CASE WHEN substr(CreatedAt, 20, 1) = '.' THEN substr(CreatedAt, 21) ELSE '' END, 'Z') || '000000', 1, 6) || 'Z'
WHERE CreatedAt GLOB '[0-9][0-9][0-9][0-9]-[0-9][0-9]-[0-9][0-9][ T][0-9][0-9]:[0-9][0-9]:[0-9][0-9]*';

COMMIT;
