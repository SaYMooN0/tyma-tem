CREATE TABLE monitored_sessions (
    session_id uuid PRIMARY KEY,
    supervisor_id uuid NOT NULL,
    participants_revision bigint NOT NULL CHECK (participants_revision >= 0)
);

CREATE TABLE monitored_attempts (
    attempt_id uuid PRIMARY KEY,
    session_id uuid NOT NULL,
    student_id uuid NOT NULL,
    finished_at timestamptz,
    gather_after timestamptz,
    gathered_at timestamptz,
    log_status text CHECK (log_status IN ('Ready', 'Incomplete')),
    event_count int CHECK (event_count >= 0),
    CHECK ((finished_at IS NULL) = (gather_after IS NULL)),
    CHECK ((gathered_at IS NULL) = (log_status IS NULL)),
    CHECK ((gathered_at IS NULL) = (event_count IS NULL)),
    CHECK (gathered_at IS NULL OR (gather_after IS NOT NULL AND gathered_at >= gather_after))
);

CREATE INDEX monitored_attempts_session ON monitored_attempts (session_id);
CREATE INDEX monitored_attempts_due
    ON monitored_attempts (gather_after, attempt_id)
    WHERE gathered_at IS NULL AND gather_after IS NOT NULL;

CREATE TABLE monitoring_events (
    event_id uuid PRIMARY KEY,
    attempt_id uuid NOT NULL REFERENCES monitored_attempts (attempt_id),
    page_instance_id uuid NOT NULL,
    sequence bigint NOT NULL CHECK (sequence > 0),
    occurred_at timestamptz NOT NULL,
    received_at timestamptz NOT NULL,
    question_id uuid,
    signal jsonb NOT NULL
);

CREATE INDEX monitoring_events_attempt_time
    ON monitoring_events (attempt_id, occurred_at, page_instance_id, sequence, event_id);
