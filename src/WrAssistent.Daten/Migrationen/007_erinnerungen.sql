-- Stand 7: Erinnerungen zu einem Kunden. Der Tag steht ohne Uhrzeit als JJJJ-MM-TT. «erledigt» ist leer, solange
-- die Erinnerung offen ist.
CREATE TABLE erinnerungen (
    id       TEXT NOT NULL PRIMARY KEY,
    kunde_id TEXT NOT NULL REFERENCES kunden (id) ON DELETE CASCADE,
    faellig  TEXT NOT NULL,
    text     TEXT NOT NULL,
    erledigt TEXT
) STRICT;

CREATE INDEX erinnerungen_kunde ON erinnerungen (kunde_id);
