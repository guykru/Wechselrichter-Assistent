-- Stand 4: Werte, die der Installateur eingibt, weil die Regeln sie offen lassen. Sie gelten für genau diese
-- Kombination und hängen an keiner Anlage. Dazu die Bezeichnung auf dem Typenschild der Batterie.
CREATE TABLE vorgaben (
    modell_id   TEXT    NOT NULL,
    batterie_id TEXT    NOT NULL,
    module      INTEGER NOT NULL,
    sollwert_id TEXT    NOT NULL,
    wert        TEXT    NOT NULL,
    zeit        TEXT    NOT NULL,
    PRIMARY KEY (modell_id, batterie_id, module, sollwert_id)
) STRICT;

ALTER TABLE anlagen ADD COLUMN batterietyp TEXT NOT NULL DEFAULT '';
