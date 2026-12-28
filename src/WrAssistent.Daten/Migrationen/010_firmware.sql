-- Stand 10: Welche Firmware die App zuletzt an einer Anlage gelesen hat, und welche Version Deye laut Installateur
-- bestätigt hat. Die Seriennummer zeigt, ob der Stand noch zum heutigen Gerät der Anlage gehört.
CREATE TABLE firmware_staende (
    anlage_id    TEXT NOT NULL PRIMARY KEY REFERENCES anlagen (id) ON DELETE CASCADE,
    modell_id    TEXT NOT NULL,
    seriennummer TEXT NOT NULL,
    main         TEXT NOT NULL,
    hmi          TEXT NOT NULL,
    zeit         TEXT NOT NULL
) STRICT;

-- «geraetetyp» ist die Bezeichnung laut Typenschild, leer für alle Geräte des Modells. «hmi» leer heisst: Deye hat
-- nur MAIN bestätigt. «quelle» sagt, woher die Angabe kommt.
CREATE TABLE firmware_freigaben (
    modell_id  TEXT NOT NULL,
    geraetetyp TEXT NOT NULL COLLATE NOCASE,
    main       TEXT NOT NULL,
    hmi        TEXT NOT NULL,
    quelle     TEXT NOT NULL CHECK (quelle <> ''),
    zeit       TEXT NOT NULL,
    PRIMARY KEY (modell_id, geraetetyp)
) STRICT;
