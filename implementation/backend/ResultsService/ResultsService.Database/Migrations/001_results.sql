CREATE TABLE result_students (
    student_id uuid PRIMARY KEY,
    group_id text NOT NULL
);

CREATE TABLE result_sessions (
    session_id uuid PRIMARY KEY,
    supervisor_id uuid,
    session_name text,
    test_version_id uuid,
    test_name text,
    participant_ids uuid[] NOT NULL DEFAULT '{}',
    roster_revision integer NOT NULL DEFAULT -1,
    visibility jsonb,
    visibility_revision integer NOT NULL DEFAULT -1,
    schedule_revision integer NOT NULL DEFAULT -1,
    starts_at timestamptz,
    ends_at timestamptz,
    cancelled_at timestamptz,
    cancellation_revision integer NOT NULL DEFAULT -1,
    finished_at timestamptz,
    expected_submissions integer CHECK (expected_submissions >= 0),
    CHECK ((finished_at IS NULL) = (expected_submissions IS NULL))
);

CREATE INDEX result_sessions_participants ON result_sessions USING gin (participant_ids);

CREATE TABLE result_attempts (
    attempt_id uuid PRIMARY KEY,
    session_id uuid NOT NULL REFERENCES result_sessions (session_id),
    student_id uuid NOT NULL,
    attempt_number integer CHECK (attempt_number > 0),
    finished_at timestamptz,
    grade_version integer CHECK (grade_version > 0),
    score numeric,
    max_score numeric,
    graded_at timestamptz,
    CHECK ((finished_at IS NULL) = (attempt_number IS NULL)),
    CHECK ((grade_version IS NULL AND score IS NULL AND max_score IS NULL AND graded_at IS NULL) OR
           (grade_version IS NOT NULL AND score IS NOT NULL AND max_score IS NOT NULL AND graded_at IS NOT NULL
               AND score >= 0 AND max_score >= score))
);

CREATE INDEX result_attempts_by_session ON result_attempts (session_id, student_id);
CREATE INDEX result_attempts_by_student ON result_attempts (student_id, session_id);
CREATE INDEX result_attempts_submitted ON result_attempts (session_id) WHERE finished_at IS NOT NULL;

CREATE TABLE result_overrides (
    session_id uuid NOT NULL REFERENCES result_sessions (session_id),
    student_id uuid NOT NULL,
    attempt_id uuid NOT NULL REFERENCES result_attempts (attempt_id),
    changed_by uuid NOT NULL,
    changed_at timestamptz NOT NULL,
    PRIMARY KEY (session_id, student_id)
);

CREATE INDEX result_overrides_by_student ON result_overrides (student_id, session_id);
