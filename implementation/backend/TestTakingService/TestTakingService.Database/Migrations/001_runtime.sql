CREATE TABLE students (
    student_id uuid PRIMARY KEY,
    group_id text NOT NULL
);
CREATE INDEX students_by_group ON students(group_id,student_id);

CREATE TABLE runtime_tests (
    test_version_id uuid PRIMARY KEY,
    name text NOT NULL,
    settings jsonb NOT NULL
);

CREATE TABLE session_runtime (
    session_id uuid PRIMARY KEY,
    test_version_id uuid,
    supervisor_id uuid,
    session_name text,
    group_ids text[] NOT NULL DEFAULT '{}',
    student_ids uuid[] NOT NULL DEFAULT '{}',
    starts_at timestamptz,
    ends_at timestamptz,
    max_attempts int CHECK (max_attempts > 0),
    schedule_revision int NOT NULL DEFAULT 0,
    details_revision int NOT NULL DEFAULT 0,
    prepared_revision int NOT NULL DEFAULT 0,
    roster_revision int NOT NULL DEFAULT 0,
    opened_announced boolean NOT NULL DEFAULT false,
    state_version bigint NOT NULL DEFAULT 1,
    finished_at timestamptz,
    cancelled_at timestamptz,
    run_number int NOT NULL DEFAULT 0,
    active_run jsonb
);
CREATE INDEX session_runtime_by_version ON session_runtime(test_version_id,starts_at)
    WHERE finished_at IS NULL AND cancelled_at IS NULL;
CREATE INDEX session_runtime_by_group ON session_runtime USING gin(group_ids);

CREATE TABLE participants (
    session_id uuid REFERENCES session_runtime(session_id) NOT NULL,
    student_id uuid NOT NULL,
    eligible boolean NOT NULL,
    attempts_used int NOT NULL DEFAULT 0,
    submitted_attempts int NOT NULL DEFAULT 0,
    last_run_id uuid,
    PRIMARY KEY (session_id,student_id)
);

CREATE TABLE attempts (
    attempt_id uuid PRIMARY KEY,
    session_id uuid NOT NULL,
    student_id uuid NOT NULL,
    run_id uuid,
    attempt_number int NOT NULL,
    started_at timestamptz NOT NULL,
    deadline timestamptz NOT NULL,
    finished_at timestamptz,
    reason text,
    sent boolean NOT NULL DEFAULT false,
    position int NOT NULL DEFAULT 0,
    variant jsonb NOT NULL,
    answers jsonb NOT NULL DEFAULT '{}',
    CONSTRAINT participant_fk FOREIGN KEY(session_id,student_id) REFERENCES participants(session_id,student_id),
    UNIQUE (session_id,student_id,attempt_number)
);
CREATE UNIQUE INDEX one_active_attempt ON attempts(session_id,student_id) WHERE finished_at IS NULL;
CREATE INDEX attempts_deadline ON attempts(deadline,session_id) WHERE finished_at IS NULL;
CREATE INDEX attempts_retention ON attempts(finished_at) WHERE sent;

CREATE TABLE attempt_requests (
    session_id uuid NOT NULL,
    student_id uuid NOT NULL,
    request_key text NOT NULL,
    attempt_id uuid NOT NULL,
    -- Keep the receipt after deleting the sent attempt, so a replay cannot create a fresh attempt.
    PRIMARY KEY (session_id,student_id,request_key)
);
CREATE TABLE run_requests (
    session_id uuid REFERENCES session_runtime(session_id) NOT NULL,
    request_key text NOT NULL,
    run_id uuid NOT NULL,
    PRIMARY KEY (session_id,request_key)
);

CREATE TABLE variant_batches (
    batch_id uuid PRIMARY KEY,
    test_version_id uuid NOT NULL,
    count int NOT NULL CHECK (count BETWEEN 1 AND 100),
    created_at timestamptz NOT NULL DEFAULT now(),
    next_try_at timestamptz NOT NULL DEFAULT now(),
    applied_at timestamptz
);
CREATE INDEX variant_batches_pending ON variant_batches(next_try_at,created_at) WHERE applied_at IS NULL;
CREATE TABLE pooled_variants (
    variant_id uuid PRIMARY KEY,
    test_version_id uuid NOT NULL,
    snapshot jsonb NOT NULL
);
CREATE INDEX pooled_variants_by_version ON pooled_variants(test_version_id,variant_id);

CREATE TABLE presence_connections (
    connection_id uuid PRIMARY KEY,
    session_id uuid NOT NULL,
    student_id uuid NOT NULL,
    expires_at timestamptz NOT NULL
);
CREATE INDEX presence_by_session ON presence_connections(session_id,student_id,expires_at);
CREATE INDEX presence_expiry ON presence_connections(expires_at);

CREATE TABLE runs (
    run_id uuid PRIMARY KEY,
    session_id uuid NOT NULL REFERENCES session_runtime(session_id),
    started_at timestamptz NOT NULL,
    finished_at timestamptz
);
