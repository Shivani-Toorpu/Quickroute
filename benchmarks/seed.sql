-- Run only on an EMPTY disposable database before first startup.
-- Recreate the early QuickRoute schema to exercise legacy link migration.
CREATE TABLE "ShortUrls" (
    "Id" serial PRIMARY KEY, "OriginalUrl" text NOT NULL, "ShortCode" text NOT NULL,
    "CreatedAt" timestamp NOT NULL DEFAULT (now() AT TIME ZONE 'UTC'), "HitCount" integer NOT NULL DEFAULT 0
);
INSERT INTO "ShortUrls" ("OriginalUrl","ShortCode")
SELECT 'https://example.org/' || n, 'bench' || n FROM generate_series(0,9999) n;
