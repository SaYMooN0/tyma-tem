ALTER TABLE sessions ADD COLUMN color text, ADD COLUMN test_name text, ADD COLUMN navigation text;

UPDATE sessions s SET navigation=p.settings->>'navigation'
FROM published_test_settings p WHERE p.test_version_id=s.test_version_id;
