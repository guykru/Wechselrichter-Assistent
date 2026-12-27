-- Stand 9: Welche Anlage aus Deye Cloud oder Solarman zu welcher Anlage der App gehört. So übernimmt sie niemand
-- zweimal. Zugangsdaten stehen nie hier, die Datenbank kommt ins Backup.
CREATE TABLE cloud_anlagen (
    anbieter  TEXT    NOT NULL CHECK (anbieter IN ('Deye', 'Solarman')),
    nummer    INTEGER NOT NULL,
    anlage_id TEXT    NOT NULL REFERENCES anlagen (id) ON DELETE CASCADE,
    PRIMARY KEY (anbieter, nummer)
) STRICT;

CREATE INDEX cloud_anlagen_anlage ON cloud_anlagen (anlage_id);
