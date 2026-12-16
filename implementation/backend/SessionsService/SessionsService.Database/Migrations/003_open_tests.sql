CREATE INDEX sessions_open_tests ON sessions(test_version_id) WHERE status IN ('Open','FinishRequested');
