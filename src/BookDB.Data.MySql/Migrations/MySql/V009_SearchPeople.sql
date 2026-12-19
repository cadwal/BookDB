-- V009_SearchPeople.sql
-- Quick search finds a book through its people, on every column a reader might remember a person by: name, sort
-- name, bio, birth and death place, website. InnoDB fills a FULLTEXT key from the rows already in the table when it
-- is added, and keeps it current on every write after.
--
-- Series and publishers get theirs in V010 and V011: each script is one ALTER that lands whole or not at all, so
-- DbUp can run it again after a failure. A conditional ALTER would need a stored procedure, and so the
-- CREATE ROUTINE privilege, which a user's own server account need not have.

ALTER TABLE `Person`
    ADD FULLTEXT KEY `IX_Person_SearchVector` (`DisplayName`, `SortName`, `Bio`, `BirthPlace`, `DeathPlace`, `Website`);
