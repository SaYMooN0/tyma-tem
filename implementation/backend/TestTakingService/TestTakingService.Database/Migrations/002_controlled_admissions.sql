ALTER TABLE runs ADD COLUMN join_code text CHECK (join_code ~ '^[0-9]{6}$');
ALTER TABLE runs ADD CONSTRAINT runs_session_join_code UNIQUE (session_id, join_code);
CREATE UNIQUE INDEX runs_active_join_code ON runs(join_code) WHERE finished_at IS NULL;
CREATE INDEX runs_recent_join_code ON runs(join_code,finished_at) WHERE join_code IS NOT NULL;
ALTER TABLE attempts ALTER COLUMN deadline DROP NOT NULL;

CREATE TABLE run_admissions (
    run_id uuid NOT NULL REFERENCES runs(run_id),
    student_id uuid NOT NULL,
    PRIMARY KEY (run_id, student_id)
);

CREATE TABLE admission_limits (
    student_id uuid PRIMARY KEY,
    failures int NOT NULL,
    reset_at timestamptz NOT NULL
);
CREATE INDEX admission_limits_expiry ON admission_limits(reset_at);

UPDATE attempts SET variant=(variant - 'testVersionId') || jsonb_build_object('testId', variant->'testVersionId')
    WHERE variant ? 'testVersionId' AND NOT (variant ? 'testId');
UPDATE pooled_variants SET snapshot=(snapshot - 'testVersionId') || jsonb_build_object('testId', snapshot->'testVersionId')
    WHERE snapshot ? 'testVersionId' AND NOT (snapshot ? 'testId');
UPDATE session_runtime SET active_run=jsonb_set(active_run, '{variant}',
    ((active_run->'variant') - 'testVersionId') || jsonb_build_object('testId', active_run->'variant'->'testVersionId'))
    WHERE (active_run->'variant') ? 'testVersionId' AND NOT ((active_run->'variant') ? 'testId');

-- Keep already started managed attempts accessible without offering new students implicit admission.
INSERT INTO run_admissions(run_id,student_id)
    SELECT DISTINCT a.run_id,a.student_id FROM attempts a JOIN runs r USING(run_id)
    WHERE r.finished_at IS NULL ON CONFLICT DO NOTHING;

DO $$
DECLARE
    existing_run uuid;
    new_code text;
BEGIN
    FOR existing_run IN
        SELECT r.run_id FROM runs r JOIN session_runtime s USING(session_id)
        WHERE r.finished_at IS NULL AND s.active_run->>'runId' = r.run_id::text
    LOOP
        LOOP
            new_code := lpad(((('x' || left(gen_random_uuid()::text, 7))::bit(28)::int) % 1000000)::text, 6, '0');
            BEGIN
                UPDATE runs SET join_code = new_code WHERE run_id = existing_run;
                EXIT;
            EXCEPTION WHEN unique_violation THEN
            END;
        END LOOP;
    END LOOP;
END $$;
