-- The clock and the variant maintenance worker run even when most sessions are archived.
CREATE INDEX runtime_unannounced ON session_runtime(starts_at, session_id)
    WHERE prepared_revision > 0 AND NOT opened_announced AND finished_at IS NULL AND cancelled_at IS NULL;
CREATE INDEX runtime_active_run ON session_runtime(session_id)
    WHERE active_run IS NOT NULL;
CREATE INDEX participants_by_student ON participants(student_id, session_id);
