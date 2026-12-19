-- V012_LoanIndexes.sql
-- A loan is found by its book (the list's Loaned to column, its sort and the Loaned out filter look up each listed
-- book's open loan) and by its borrower (the borrower's loans, the delete guard). Without these indexes every such
-- lookup reads the whole Loan table. MySQL has had both since its V001.

CREATE INDEX IF NOT EXISTS IX_Loan_BookId     ON Loan(BookId);
CREATE INDEX IF NOT EXISTS IX_Loan_BorrowerId ON Loan(BorrowerId);
