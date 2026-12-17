ALTER TABLE session_runtime
    ADD COLUMN submission_cutoff timestamptz,
    ADD COLUMN pilot boolean NOT NULL DEFAULT false;
CREATE INDEX closed_sessions_by_supervisor ON session_runtime(supervisor_id, session_id)
    WHERE finished_at IS NOT NULL AND cancelled_at IS NULL;
CREATE INDEX history_session_students ON attempt_history(session_id, student_id);
