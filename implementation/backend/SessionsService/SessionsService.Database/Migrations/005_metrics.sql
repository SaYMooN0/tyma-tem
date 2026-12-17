-- Metadata travels with the publication event. Older versions without provenance
-- remain unmeasured rather than being reported as zero bank use.
ALTER TABLE published_test_settings
    ADD COLUMN draft_id uuid,
    ADD COLUMN author_id uuid,
    ADD COLUMN test_name text,
    ADD COLUMN draft_created_at timestamptz,
    ADD COLUMN published_at timestamptz,
    ADD COLUMN first_question_count int,
    ADD COLUMN first_bank_count int,
    ADD COLUMN pilot boolean NOT NULL DEFAULT false,
    ADD COLUMN baseline_minutes numeric CHECK (baseline_minutes > 0);
CREATE INDEX published_metrics_author ON published_test_settings(author_id, draft_id);

ALTER TABLE sessions ADD COLUMN first_group_at timestamptz;
CREATE INDEX first_group_assignment ON sessions(supervisor_id, test_version_id, first_group_at)
    WHERE first_group_at IS NOT NULL;
