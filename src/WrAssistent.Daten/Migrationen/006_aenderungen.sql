-- Stand 6: Änderungen am Gerät (Etappe 3). Vor jeder steht das Gerät mit allen gelesenen Registern da. Eine Änderung,
-- die nie beendet wurde, hat ein unbekanntes Ergebnis: Die App ist nach dem Senden vielleicht abgestürzt.
CREATE TABLE geraetestaende (
    id           TEXT NOT NULL PRIMARY KEY,
    anlage_id    TEXT NOT NULL REFERENCES anlagen (id) ON DELETE CASCADE,
    zeit         TEXT NOT NULL,
    modell_id    TEXT NOT NULL,
    seriennummer TEXT NOT NULL,
    firmware     TEXT NOT NULL,
    register     TEXT NOT NULL
) STRICT;

CREATE INDEX geraetestaende_anlage ON geraetestaende (anlage_id);

-- Die Rohwerte stehen als Zahlen mit Leerzeichen dazwischen, daneben derselbe Wert zum Lesen.
CREATE TABLE aenderungen (
    id                 TEXT NOT NULL PRIMARY KEY,
    anlage_id          TEXT NOT NULL REFERENCES anlagen (id) ON DELETE CASCADE,
    geraetestand_id    TEXT NOT NULL REFERENCES geraetestaende (id) ON DELETE CASCADE,
    sollwert_id        TEXT NOT NULL,
    bezeichnung        TEXT NOT NULL,
    wert_status        TEXT NOT NULL CHECK (wert_status IN ('Bestaetigt', 'Offen')),
    start              INTEGER NOT NULL,
    vorher             TEXT NOT NULL,
    nachher            TEXT NOT NULL,
    gelesen            TEXT,
    vorher_text        TEXT NOT NULL,
    nachher_text       TEXT NOT NULL,
    gelesen_text       TEXT NOT NULL,
    stand              TEXT NOT NULL CHECK (stand IN ('Begonnen', 'Bestaetigt', 'NichtUebernommen', 'Abgelehnt', 'Ungewiss')),
    hinweis            TEXT NOT NULL,
    begonnen           TEXT NOT NULL,
    beendet            TEXT,
    macht_rueckgaengig TEXT REFERENCES aenderungen (id) ON DELETE CASCADE,
    CHECK ((stand = 'Begonnen') = (beendet IS NULL))
) STRICT;

CREATE INDEX aenderungen_anlage ON aenderungen (anlage_id);
CREATE INDEX aenderungen_geraetestand ON aenderungen (geraetestand_id);
CREATE INDEX aenderungen_rueckgaengig ON aenderungen (macht_rueckgaengig);
