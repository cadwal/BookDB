-- V011_DropCategoryCollection.sql
-- A category is not tied to a collection. The table held only V001's seed, every category paired with every
-- collection, and nothing read it; a category or collection added later never had a row.

DROP TABLE IF EXISTS "CategoryCollection";
