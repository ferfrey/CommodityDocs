-- Runs automatically the first time the Postgres container is created.
-- To recreate the database: docker compose down -v && docker compose up -d

CREATE EXTENSION IF NOT EXISTS vector;

CREATE TABLE documents (
    id            uuid PRIMARY KEY,
    title         text        NOT NULL,
    content_hash  text        NOT NULL UNIQUE,
    created_at    timestamptz NOT NULL DEFAULT now()
);

CREATE TABLE chunks (
    id           uuid PRIMARY KEY,
    document_id  uuid    NOT NULL REFERENCES documents (id) ON DELETE CASCADE,
    chunk_index  int     NOT NULL,
    page_number  int     NOT NULL,
    content      text    NOT NULL,
    embedding    vector(1536) NOT NULL,          -- text-embedding-3-small model dimension, in case of changing model, this needs to be updated.
    UNIQUE (document_id, chunk_index)
);

-- Approximate (HNSW) index for cosine similarity search.
-- Only used when the query orders by distance with the same operator (<=>).
CREATE INDEX chunks_embedding_hnsw ON chunks USING hnsw (embedding vector_cosine_ops);

CREATE INDEX chunks_document_id ON chunks (document_id);
