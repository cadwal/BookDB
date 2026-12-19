-- V006_VolumeTitle.sql
-- The title Readerware keeps for a volume. A script of its own, with V007 for the chapter, so that each is one ALTER
-- that lands whole or not at all and DbUp can run it again after a failure; a conditional ALTER would
-- need a stored procedure, and so the CREATE ROUTINE privilege, which a user's own server account need not have.

ALTER TABLE `BookVolume`
    ADD COLUMN `Title` TEXT NULL;
