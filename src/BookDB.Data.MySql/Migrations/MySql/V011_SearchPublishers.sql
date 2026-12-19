-- V011_SearchPublishers.sql
-- Quick search finds a book through its publisher's name. One ALTER, as V009 explains.

ALTER TABLE `Publisher`
    ADD FULLTEXT KEY `IX_Publisher_SearchVector` (`Name`);
