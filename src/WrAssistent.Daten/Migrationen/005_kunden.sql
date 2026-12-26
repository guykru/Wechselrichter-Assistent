-- Stand 5: Kunden mit ihren Anlagen und ein Verlauf. Anlagen von früher haben noch keinen Kunden, Fotos von früher
-- kein Datum. Beides bleibt leer, bis es jemand weiss.
CREATE TABLE kunden (
    id      TEXT NOT NULL PRIMARY KEY,
    name    TEXT NOT NULL,
    adresse TEXT NOT NULL,
    telefon TEXT NOT NULL,
    email   TEXT NOT NULL,
    notiz   TEXT NOT NULL
) STRICT;

ALTER TABLE anlagen ADD COLUMN kunde_id TEXT REFERENCES kunden (id) ON DELETE CASCADE;
CREATE INDEX anlagen_kunde ON anlagen (kunde_id);

ALTER TABLE fotos ADD COLUMN zeit TEXT;

-- Ein Eintrag gehört entweder zu einer Anlage oder direkt zum Kunden. So zieht er mit, wenn die Anlage den Kunden
-- wechselt. Das PDF liegt hier drin, damit jede Sicherung es ohne weiteres enthält.
CREATE TABLE verlauf (
    id        TEXT NOT NULL PRIMARY KEY,
    kunde_id  TEXT REFERENCES kunden (id) ON DELETE CASCADE,
    anlage_id TEXT REFERENCES anlagen (id) ON DELETE CASCADE,
    art       TEXT NOT NULL CHECK (art IN ('Besuch', 'Einstellprotokoll', 'Pruefbericht')),
    zeit      TEXT NOT NULL,
    text      TEXT NOT NULL,
    dateiname TEXT NOT NULL,
    pdf       BLOB,
    CHECK ((kunde_id IS NULL) <> (anlage_id IS NULL))
) STRICT;

CREATE INDEX verlauf_kunde ON verlauf (kunde_id);
CREATE INDEX verlauf_anlage ON verlauf (anlage_id);
