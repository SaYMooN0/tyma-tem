-- No answer contents. The same attempt id survives archival in attempt_history.
CREATE TABLE attempt_actions (
    attempt_id uuid NOT NULL,
    occurred_at timestamptz NOT NULL,
    position int NOT NULL,
    question_id uuid,
    kind text NOT NULL CHECK (kind IN ('Navigated','Answered','Edited'))
);
CREATE INDEX actions_by_attempt ON attempt_actions(attempt_id, occurred_at);
CREATE INDEX history_by_session ON attempt_history(session_id, attempt_id);

-- Store the teacher's transition once, regardless of audience size.
CREATE TABLE run_transitions (
    run_id uuid NOT NULL REFERENCES runs(run_id),
    position int NOT NULL,
    occurred_at timestamptz NOT NULL,
    question_id uuid NOT NULL,
    PRIMARY KEY (run_id, position)
);
