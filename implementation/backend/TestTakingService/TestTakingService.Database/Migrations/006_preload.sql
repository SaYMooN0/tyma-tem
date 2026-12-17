-- Existing live attempts must also survive cache eviction. Archived attempts need no key.
ALTER TABLE attempts ADD COLUMN preload_secret bytea CHECK (octet_length(preload_secret)=32);
ALTER TABLE attempts ALTER COLUMN preload_secret SET DEFAULT (uuid_send(gen_random_uuid()) || uuid_send(gen_random_uuid()));
UPDATE attempts SET preload_secret=uuid_send(gen_random_uuid()) || uuid_send(gen_random_uuid())
    WHERE finished_at IS NULL;
