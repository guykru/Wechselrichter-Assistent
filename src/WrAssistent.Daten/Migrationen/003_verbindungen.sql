-- Stand 3: Verbindungsdaten zum Auslesen, höchstens eine Zeile je Anlage. Nie Passwörter.
CREATE TABLE verbindungen (
    anlage_id           TEXT    NOT NULL PRIMARY KEY REFERENCES anlagen (id) ON DELETE CASCADE,
    ip_adresse          TEXT,
    logger_seriennummer INTEGER,
    modbus_adresse      INTEGER,
    verbindungsart      TEXT CHECK (verbindungsart IN ('Automatisch', 'Solarman', 'ModbusTcp')),
    logger_firmware     TEXT,
    modell_id           TEXT
) STRICT;
