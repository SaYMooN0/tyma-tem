ALTER TABLE attempts
    ADD COLUMN question_deadlines jsonb NOT NULL DEFAULT '{}'::jsonb;
