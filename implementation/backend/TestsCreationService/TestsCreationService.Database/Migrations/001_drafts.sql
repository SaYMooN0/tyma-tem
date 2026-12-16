CREATE TABLE test_drafts (
    draft_id uuid PRIMARY KEY,
    author_id uuid NOT NULL,
    created_at timestamptz NOT NULL,
    updated_at timestamptz NOT NULL,
    revision int NOT NULL CHECK (revision > 0),
    content jsonb NOT NULL
);
CREATE INDEX test_drafts_by_author ON test_drafts (author_id, updated_at DESC);
CREATE TABLE draft_publications (
    publication_id uuid PRIMARY KEY,
    draft_id uuid NOT NULL REFERENCES test_drafts(draft_id),
    draft_revision int NOT NULL,
    requested_at timestamptz NOT NULL,
    published_version uuid,
    UNIQUE (draft_id, draft_revision)
);
