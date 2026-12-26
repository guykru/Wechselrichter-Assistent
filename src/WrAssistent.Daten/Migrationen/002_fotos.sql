-- Stand 2: Fotos. Die Bilddateien liegen im Ordner «fotos» neben der Datenbank, hier steht nur der Name.
CREATE TABLE fotos (
    id         TEXT NOT NULL PRIMARY KEY,
    anlage_id  TEXT NOT NULL REFERENCES anlagen (id) ON DELETE CASCADE,
    schritt_id TEXT NOT NULL,
    dateiname  TEXT NOT NULL,
    sha256     TEXT NOT NULL
) STRICT;

CREATE INDEX fotos_anlage ON fotos (anlage_id);
