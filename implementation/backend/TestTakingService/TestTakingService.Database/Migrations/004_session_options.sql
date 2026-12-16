ALTER TABLE session_runtime
    ADD COLUMN monitoring_enabled boolean NOT NULL DEFAULT true,
    ADD COLUMN obfuscation_enabled boolean NOT NULL DEFAULT false;
