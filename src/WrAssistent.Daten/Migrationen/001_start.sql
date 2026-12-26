-- Stand 1: Anlagen mit Fortschritt, Istwerten und Entscheidungen, dazu Einstellungen.
-- Daten als ISO 8601 mit Offset, Dezimalzahlen als Text mit Punkt.
CREATE TABLE anlagen (
    id                      TEXT    NOT NULL PRIMARY KEY,
    name                    TEXT    NOT NULL,
    ort                     TEXT    NOT NULL,
    art                     TEXT    NOT NULL,
    modell_id               TEXT    NOT NULL,
    batterie_id             TEXT    NOT NULL,
    module                  INTEGER NOT NULL,
    wp                      INTEGER NOT NULL,
    cos_phi                 TEXT,
    weiterer_wechselrichter INTEGER NOT NULL,
    generator               INTEGER NOT NULL,
    geraetetyp              TEXT    NOT NULL,
    seriennummer            TEXT    NOT NULL,
    firmware                TEXT    NOT NULL,
    geaendert               TEXT    NOT NULL,
    bemerkung               TEXT    NOT NULL DEFAULT ''
) STRICT;

CREATE TABLE schritte (
    anlage_id  TEXT NOT NULL REFERENCES anlagen (id) ON DELETE CASCADE,
    schritt_id TEXT NOT NULL,
    stand      TEXT NOT NULL,
    PRIMARY KEY (anlage_id, schritt_id)
) STRICT;

CREATE TABLE istwerte (
    anlage_id   TEXT NOT NULL REFERENCES anlagen (id) ON DELETE CASCADE,
    sollwert_id TEXT NOT NULL,
    wert        TEXT NOT NULL,
    zeit        TEXT NOT NULL,
    herkunft    TEXT NOT NULL CHECK (herkunft IN ('Abgetippt', 'Ausgelesen')),
    PRIMARY KEY (anlage_id, sollwert_id)
) STRICT;

CREATE TABLE entscheidungen (
    anlage_id    TEXT NOT NULL REFERENCES anlagen (id) ON DELETE CASCADE,
    sollwert_id  TEXT NOT NULL,
    entscheid    TEXT NOT NULL,
    begruendung  TEXT NOT NULL,
    PRIMARY KEY (anlage_id, sollwert_id)
) STRICT;

CREATE TABLE einstellungen (
    schluessel TEXT NOT NULL PRIMARY KEY,
    wert       TEXT NOT NULL
) STRICT;
