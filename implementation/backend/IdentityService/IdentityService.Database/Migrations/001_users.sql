CREATE TABLE users (
    user_id uuid PRIMARY KEY CHECK (user_id <> '00000000-0000-0000-0000-000000000000'),
    login text COLLATE "C" NOT NULL UNIQUE,
    password_hash text NOT NULL,
    role text NOT NULL CHECK (role IN ('Student', 'Teacher')),
    group_id text,
    first_name text NOT NULL CHECK (char_length(first_name) BETWEEN 1 AND 100),
    last_name text NOT NULL CHECK (char_length(last_name) BETWEEN 1 AND 100),
    middle_name text NOT NULL CHECK (char_length(middle_name) BETWEEN 1 AND 100),
    CHECK ((role = 'Student') = (group_id IS NOT NULL))
);

CREATE INDEX users_directory_order ON users (last_name, first_name, middle_name, user_id);
CREATE INDEX users_role_group ON users (role, group_id);
