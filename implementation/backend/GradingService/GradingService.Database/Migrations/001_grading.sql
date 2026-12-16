CREATE TABLE attempt_grading (
    attempt_id uuid PRIMARY KEY,
    session_id uuid NOT NULL,
    student_id uuid NOT NULL,
    supervisor_id uuid,
    work jsonb,
    monitoring jsonb,
    monitoring_gathered_at timestamptz,
    CHECK ((work IS NULL) = (supervisor_id IS NULL)),
    CHECK ((monitoring IS NULL) = (monitoring_gathered_at IS NULL))
);
