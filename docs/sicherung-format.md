# Format der Sicherungsdatei

Diese Beschreibung genügt, um eine Sicherung auch ohne die App zu lesen. Nötig ist nur das Passwort. Ohne Passwort sind die Daten verloren, es gibt keinen zweiten Schlüssel.

Dateiname: `wra-JJJJMMTT-HHMMSS.wrsicherung` (Ortszeit).

## Aufbau (Formatversion 1)

| Ab Byte | Länge | Inhalt |
| --- | --- | --- |
| 0 | 4 | Kennung `WRS1` (ASCII) |
| 4 | 16 | Salt, zufällig |
| 20 | 12 | Nonce, zufällig |
| 32 | Dateilänge − 48 | verschlüsseltes ZIP |
| Ende − 16 | 16 | Prüfwert (GCM-Tag) |

- **Schlüssel:** PBKDF2 mit HMAC-SHA-256, 600 000 Runden, 32 Byte. Eingabe ist das Passwort in Unicode-Normalform NFC, als UTF-8 ohne BOM, und das Salt.
- **Verschlüsselung:** AES-256-GCM mit dem Nonce, Tag 16 Byte.
- **Zusatzdaten (AAD):** die ersten 32 Byte der Datei (Kennung, Salt, Nonce). Sie sind nicht verschlüsselt, aber gegen Änderung geschützt.

## Inhalt des ZIP

| Eintrag | Inhalt |
| --- | --- |
| `daten.db` | SQLite-Datenbank, eine einzelne Datei ohne WAL |
| `fotos/<Name>` | die Fotos, Namen wie in der Tabelle `fotos` |
| `inhalt.json` | Verzeichnis, siehe unten |

`inhalt.json` (UTF-8):

```json
{
  "format": 1,
  "zeit": "2026-06-15T12:00:00+02:00",
  "schemaVersion": 2,
  "anlagen": 1,
  "dateien": [
    { "name": "daten.db", "groesse": 40960, "sha256": "64 Zeichen, hexadezimal, klein" }
  ],
  "fehlend": [ "fotos/<Name>" ]
}
```

- `format`: Version dieses Formats. `zeit`: Zeitpunkt der Sicherung. `schemaVersion`: Stand der Datenbank (`PRAGMA user_version`).
- `dateien`: jeder Eintrag des ZIP ausser `inhalt.json`, mit Länge in Byte und SHA-256.
- `fehlend`: Fotos, die in der Datenbank stehen, deren Datei beim Sichern aber nicht mehr da war.

Die Datei mit dem gespeicherten Passwort (`sicherung.tresor`) ist nie enthalten.

## Von Hand entschlüsseln

Mit Python 3 und dem Paket `cryptography` (`pip install cryptography`). Aufruf: `python entschluesseln.py sicherung.wrsicherung inhalt.zip`

```python
import getpass, hashlib, sys, unicodedata
from cryptography.hazmat.primitives.ciphers.aead import AESGCM

daten = open(sys.argv[1], "rb").read()
assert daten[:4] == b"WRS1", "keine Sicherung"
passwort = unicodedata.normalize("NFC", getpass.getpass("Passwort: ")).encode("utf-8")
schluessel = hashlib.pbkdf2_hmac("sha256", passwort, daten[4:20], 600_000, 32)
# AESGCM erwartet den Tag am Ende der Daten, so wie er in der Datei steht.
klar = AESGCM(schluessel).decrypt(daten[20:32], daten[32:], daten[:32])
open(sys.argv[2], "wb").write(klar)
```

Die entstandene ZIP-Datei enthält Kundendaten unverschlüsselt. Nach dem Gebrauch löschen.
