CREATE TABLE attempt_history (
    attempt_id uuid PRIMARY KEY,
    session_id uuid NOT NULL,
    student_id uuid NOT NULL,
    run_id uuid,
    attempt_number int NOT NULL,
    started_at timestamptz NOT NULL,
    deadline timestamptz,
    finished_at timestamptz NOT NULL,
    position int NOT NULL,
    variant jsonb NOT NULL,
    answers jsonb NOT NULL
);
