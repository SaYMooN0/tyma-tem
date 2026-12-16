ALTER TABLE monitored_attempts ADD COLUMN started_at timestamptz;
CREATE TABLE presence_points (
    attempt_id uuid NOT NULL REFERENCES monitored_attempts(attempt_id),
    page_instance_id uuid NOT NULL,
    sequence bigint NOT NULL CHECK (sequence > 0),
    visible boolean NOT NULL,
    focused boolean NOT NULL,
    received_at timestamptz NOT NULL,
    PRIMARY KEY (attempt_id,page_instance_id,sequence)
);

CREATE INDEX monitoring_events_page ON monitoring_events(attempt_id,page_instance_id,sequence);
