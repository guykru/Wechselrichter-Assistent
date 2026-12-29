# Format der Sicherungsdatei

Diese Beschreibung genügt, um eine Sicherung auch ohne die App zu lesen. Nötig ist nur das Passwort. Ohne Passwort sind die Daten verloren, es gibt keinen zweiten Schlüssel.

Dateiname: `wra-JJJJMMTT-HHMMSS-anlagen-N.wrsicherung` (Ortszeit, N ist die Anzahl Anlagen). Der Name ist nicht verschlüsselt. Beim Aufräumen vergleicht die App N, ohne die Dateien zu öffnen. Fehlt N, ist die Anzahl unbekannt, und die App löscht die Datei nicht. Die Testversion zum Schreiben nennt ihre Dateien `wra-schreibtest-…`. Keine der beiden Versionen zeigt oder löscht die Backups der anderen.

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
| `daten.db` | SQLite-Datenbank, eine einzelne Datei ohne WAL. Ab Schema 5 auch mit Kunden, Besuchen und den gespeicherten PDF (Tabellen `kunden` und `verlauf`), ab Schema 6 mit den Änderungen am Gerät (Tabellen `geraetestaende` und `aenderungen`) |
| `fotos/<Name>` | die Fotos, Namen wie in der Tabelle `fotos`: 32 Zeichen `0-9a-f`, dann `.jpg` oder `.png` |
| `inhalt.json` | Verzeichnis, siehe unten |

`inhalt.json` (UTF-8):

```json
{
  "format": 1,
  "zeit": "2026-06-15T12:00:00+02:00",
  "schemaVersion": 6,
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

Die Dateien mit gespeicherten Geheimnissen (`sicherung.tresor`, `cloud.tresor`, `geraet.tresor`) sind nie enthalten.

Ausgepackt sind alle Einträge zusammen höchstens 2 147 483 591 Byte gross (rund 2 GB), `inhalt.json` allein höchstens 64 MB.

## Wiederherstellen

Vor dem ersten Schreiben prüft die App: Kennung, Passwort und Prüfwert, Format und Schema, Namen, Grössen, Prüfsummen, `PRAGMA integrity_check` und die Anzahl Anlagen. Andere, doppelte oder nicht aufgeführte Einträge führen zur Ablehnung. Ein neueres `format` oder eine höhere `schemaVersion` meldet sie als «zu neu», eine ältere Datenbank hebt sie auf ihrer Arbeitskopie an.

Im Datenordner entstehen dabei:

| Name | Inhalt |
| --- | --- |
| `vor-wiederherstellung/JJJJ-MM-TT_HHMMSS/` | der Stand davor: `daten.db` und `fotos`. Die neuesten 3 bleiben. War die Datenbank beschädigt, liegen ihre Dateien unverändert da. |
| `vor-umstellung/stand-N_JJJJ-MM-TT_HHMMSS.db` | nicht vom Wiederherstellen: Kopie der Datenbank im Schema N, bevor eine neue Version sie umstellt. Die neuesten 2 bleiben. Ohne Passwort, löschbar unter «Datenschutz». |
| `vor-wiederherstellung/doppelt-1/` | nur nach einer Störung: Dateien, die doppelt waren oder nicht zum Stand gehörten. Die App löscht sie nie von selbst, nur auf Wunsch unter «Datenschutz». |
| `wiederherstellung-arbeit/` | Arbeitskopie, verschwindet am Ende. Lässt sie sich nicht löschen, versucht es jeder Start wieder, und bis dahin beginnt kein neues Wiederherstellen. |
| `wiederherstellung-zurueck.marke` | Tausch läuft. Nach einem Stromausfall holt der nächste Start den alten Stand zurück. |
| `wiederherstellung-fertigstellen.marke` | Tausch läuft. Der nächste Start stellt den neuen Stand fertig. |

Liegt eine Marke da, weder sie noch den Arbeitsordner löschen: Darin sind Daten. Die App neu starten genügt. In der Marke steht nach `Vorhanden: `, was es vor dem Tausch gab, getrennt mit `|`. Fehlt davon etwas, weil jemand den Arbeitsordner gelöscht hat, startet die App nicht leer, sondern nennt den Ordner in `vor-wiederherstellung`, aus dem es zurückzukopieren ist.

Alle Einstellungen, deren Schlüssel mit `sicherung.` beginnt, bleiben die des Rechners: Zielordner, letztes Backup und sein Ergebnis, ob das Passwort im Tresor gilt, ob täglich gesichert wird. Aus der Sicherung kommt höchstens der Zielordner, wenn der Rechner noch keinen hat.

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
