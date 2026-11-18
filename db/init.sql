-- Runs automatically the first time the Postgres container is created.
-- To recreate the database: docker compose down -v && docker compose up -d

CREATE EXTENSION IF NOT EXISTS vector;