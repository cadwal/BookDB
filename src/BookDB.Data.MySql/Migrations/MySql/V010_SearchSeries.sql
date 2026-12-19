-- V010_SearchSeries.sql
-- Quick search finds a book through its series' name. One ALTER, as V009 explains.

ALTER TABLE `Series`
    ADD FULLTEXT KEY `IX_Series_SearchVector` (`Name`);
