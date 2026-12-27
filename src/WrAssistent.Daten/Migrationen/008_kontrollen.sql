-- Stand 8: Jahreskontrollen. Der Verlauf nimmt neu auch Kontrollberichte an. SQLite kann die Prüfung einer Spalte
-- nicht ändern, darum entsteht die Tabelle neu und übernimmt alle Einträge samt PDF.
CREATE TABLE verlauf_neu (
    id        TEXT NOT NULL PRIMARY KEY,
    kunde_id  TEXT REFERENCES kunden (id) ON DELETE CASCADE,
    anlage_id TEXT REFERENCES anlagen (id) ON DELETE CASCADE,
    art       TEXT NOT NULL CHECK (art IN ('Besuch', 'Einstellprotokoll', 'Pruefbericht', 'Kontrollbericht')),
    zeit      TEXT NOT NULL,
    text      TEXT NOT NULL,
    dateiname TEXT NOT NULL,
    pdf       BLOB,
    CHECK ((kunde_id IS NULL) <> (anlage_id IS NULL))
) STRICT;

INSERT INTO verlauf_neu (id, kunde_id, anlage_id, art, zeit, text, dateiname, pdf)
SELECT id, kunde_id, anlage_id, art, zeit, text, dateiname, pdf FROM verlauf ORDER BY rowid;

DROP TABLE verlauf;
ALTER TABLE verlauf_neu RENAME TO verlauf;

CREATE INDEX verlauf_kunde ON verlauf (kunde_id);
CREATE INDEX verlauf_anlage ON verlauf (anlage_id);

-- Was die App bei einer Kontrolle vom Gerät gelesen hat, als JSON. Damit vergleicht die nächste Kontrolle.
CREATE TABLE kontrollen (
    id        TEXT NOT NULL PRIMARY KEY,
    anlage_id TEXT NOT NULL REFERENCES anlagen (id) ON DELETE CASCADE,
    zeit      TEXT NOT NULL,
    stand     TEXT NOT NULL
) STRICT;

CREATE INDEX kontrollen_anlage ON kontrollen (anlage_id);
