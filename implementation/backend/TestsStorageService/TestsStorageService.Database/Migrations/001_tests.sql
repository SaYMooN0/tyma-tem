CREATE TABLE published_tests (
    test_version_id uuid PRIMARY KEY,
    publication_id uuid NOT NULL UNIQUE,
    draft_id uuid NOT NULL,
    author_id uuid NOT NULL,
    published_at timestamptz NOT NULL,
    archived_at timestamptz,
    generator_version int NOT NULL,
    content jsonb NOT NULL
);
CREATE INDEX published_tests_catalog ON published_tests (published_at DESC,test_version_id);
