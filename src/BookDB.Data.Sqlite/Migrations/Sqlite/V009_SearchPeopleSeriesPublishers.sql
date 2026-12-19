-- V009_SearchPeopleSeriesPublishers.sql
-- Quick search finds a book through its people, its series and its publisher. Each gets an external-content FTS5
-- index over its own table, with the same tokenizer and prefix syntax as fts_books, kept current by triggers as
-- fts_books is, and filled once here from the rows already in the library. A person is indexed on every column a
-- reader might remember them by: name, sort name, bio, birth and death place, website.
--
-- One transaction, so a failure part way leaves no index without its triggers.

BEGIN;

CREATE VIRTUAL TABLE fts_persons USING fts5(
    DisplayName,
    SortName,
    Bio,
    BirthPlace,
    DeathPlace,
    Website,
    content='Person',
    content_rowid='PersonId'
);

CREATE TRIGGER fts_persons_ai AFTER INSERT ON Person BEGIN
    INSERT INTO fts_persons(rowid, DisplayName, SortName, Bio, BirthPlace, DeathPlace, Website) VALUES (new.PersonId, new.DisplayName, new.SortName, new.Bio, new.BirthPlace, new.DeathPlace, new.Website);
END;

CREATE TRIGGER fts_persons_ad AFTER DELETE ON Person BEGIN
    INSERT INTO fts_persons(fts_persons, rowid, DisplayName, SortName, Bio, BirthPlace, DeathPlace, Website) VALUES ('delete', old.PersonId, old.DisplayName, old.SortName, old.Bio, old.BirthPlace, old.DeathPlace, old.Website);
END;

CREATE TRIGGER fts_persons_au AFTER UPDATE ON Person BEGIN
    INSERT INTO fts_persons(fts_persons, rowid, DisplayName, SortName, Bio, BirthPlace, DeathPlace, Website) VALUES ('delete', old.PersonId, old.DisplayName, old.SortName, old.Bio, old.BirthPlace, old.DeathPlace, old.Website);
    INSERT INTO fts_persons(rowid, DisplayName, SortName, Bio, BirthPlace, DeathPlace, Website) VALUES (new.PersonId, new.DisplayName, new.SortName, new.Bio, new.BirthPlace, new.DeathPlace, new.Website);
END;

INSERT INTO fts_persons(fts_persons) VALUES ('rebuild');

CREATE VIRTUAL TABLE fts_series USING fts5(
    Name,
    content='Series',
    content_rowid='SeriesId'
);

CREATE TRIGGER fts_series_ai AFTER INSERT ON Series BEGIN
    INSERT INTO fts_series(rowid, Name) VALUES (new.SeriesId, new.Name);
END;

CREATE TRIGGER fts_series_ad AFTER DELETE ON Series BEGIN
    INSERT INTO fts_series(fts_series, rowid, Name) VALUES ('delete', old.SeriesId, old.Name);
END;

CREATE TRIGGER fts_series_au AFTER UPDATE ON Series BEGIN
    INSERT INTO fts_series(fts_series, rowid, Name) VALUES ('delete', old.SeriesId, old.Name);
    INSERT INTO fts_series(rowid, Name) VALUES (new.SeriesId, new.Name);
END;

INSERT INTO fts_series(fts_series) VALUES ('rebuild');

CREATE VIRTUAL TABLE fts_publishers USING fts5(
    Name,
    content='Publisher',
    content_rowid='PublisherId'
);

CREATE TRIGGER fts_publishers_ai AFTER INSERT ON Publisher BEGIN
    INSERT INTO fts_publishers(rowid, Name) VALUES (new.PublisherId, new.Name);
END;

CREATE TRIGGER fts_publishers_ad AFTER DELETE ON Publisher BEGIN
    INSERT INTO fts_publishers(fts_publishers, rowid, Name) VALUES ('delete', old.PublisherId, old.Name);
END;

CREATE TRIGGER fts_publishers_au AFTER UPDATE ON Publisher BEGIN
    INSERT INTO fts_publishers(fts_publishers, rowid, Name) VALUES ('delete', old.PublisherId, old.Name);
    INSERT INTO fts_publishers(rowid, Name) VALUES (new.PublisherId, new.Name);
END;

INSERT INTO fts_publishers(fts_publishers) VALUES ('rebuild');

COMMIT;
