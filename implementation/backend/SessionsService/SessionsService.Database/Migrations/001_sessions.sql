CREATE TABLE published_test_settings (
    test_version_id uuid PRIMARY KEY,
    settings jsonb NOT NULL
);
CREATE TABLE sessions (
    session_id uuid PRIMARY KEY,
    test_version_id uuid NOT NULL,
    supervisor_id uuid NOT NULL,
    name text NOT NULL,
    group_ids text[] NOT NULL,
    student_ids uuid[] NOT NULL,
    starts_at timestamptz,
    ends_at timestamptz,
    max_attempts int CHECK (max_attempts > 0),
    result_visibility jsonb NOT NULL,
    revision int NOT NULL,
    preparation_requested_revision int,
    manually_started boolean NOT NULL DEFAULT false,
    status text NOT NULL DEFAULT 'Open' CHECK (status IN ('Open','FinishRequested','Finished','Cancelled')),
    closure_at timestamptz
);
CREATE INDEX sessions_supervisor ON sessions(supervisor_id,starts_at);
CREATE INDEX sessions_students ON sessions USING gin(student_ids);
CREATE INDEX sessions_groups ON sessions USING gin(group_ids);
CREATE INDEX sessions_preparation ON sessions(starts_at) WHERE status='Open';
CREATE INDEX sessions_finish ON sessions(ends_at) WHERE status='Open';
