CREATE TABLE attachments (
    object_key uuid PRIMARY KEY,
    author_id uuid NOT NULL,
    kind text NOT NULL CHECK (kind IN ('image','audio','file')),
    file_name text NOT NULL,
    mime_type text NOT NULL,
    size bigint NOT NULL CHECK (size BETWEEN 1 AND 16777216),
    published boolean NOT NULL DEFAULT false
);

CREATE TABLE publication_attachments (
    publication_id uuid NOT NULL REFERENCES draft_publications(publication_id),
    object_key uuid NOT NULL REFERENCES attachments(object_key),
    PRIMARY KEY (publication_id,object_key)
);
