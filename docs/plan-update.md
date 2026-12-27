# Update über GitHub

**Ziel:** Die App holt und installiert eine neue Version selbst, wenn man auf einen Knopf drückt.

**Entscheid (Guy, 27.12.2026, bestätigt):** Die App sucht nur auf Knopfdruck. Von selbst geht sie nie ins Internet.

## Ablauf

1. Neuer Bereich «Update» in der Kopfzeile, mit der installierten Version und dem Knopf «Nach Update suchen».
2. Die App fragt bei GitHub die neuste veröffentlichte Version ab. Gibt es keine neuere, steht das da.
3. «Herunterladen und installieren» lädt das Setup, prüft es, startet es und schliesst die App. Das Setup zeigt nur den Fortschritt und öffnet danach die neue Version.
4. Wer die Seite während des Ladens verlässt, bricht ab. Es ist dann nichts geändert.

## Regeln

- Die Adresse ist fest im Programm und nennt das Repository mit seiner Nummer (1512679736 in `GithubUpdates`), nicht mit dem Namen: Übernimmt jemand einen frei gewordenen Namen, führt das nicht zu ihm.
- Nur veröffentlichte Versionen `v1.2.3`, die neuer sind als die installierte. Keine Entwürfe, keine Vorabversionen, nie zurück.
- Nur das Setup oder DMG mit dem Namen der normalen App, nur über https von github.com, nur mit SHA-256 von GitHub. Grösse und Prüfsumme müssen stimmen, sonst wird die Datei gelöscht und nichts gestartet. Zwischen Prüfung und Start bleibt die Datei gegen Änderungen gesperrt.
- Gesendet wird nichts über Kunden, Anlagen, Geräte, Rechner oder installierte Version.
- Installieren geht unter Windows und auf dem Mac, dort nur, wenn die App nicht direkt aus dem DMG läuft. Anderswo nennt die Seite die neue Version bloss.
- Beide Dateien liegen im selben Release. Fehlt das DMG noch, sagt die App auf dem Mac, dass es die Version noch nicht für dieses System gibt.
- Ein laufendes Backup wird zuerst fertig.
- Die Testversion, die auf ein Gerät schreiben kann, hat diesen Bereich nicht.

## Auf dem Mac

Ein Setup gibt es dort nicht. Nach Grösse und Prüfsumme prüft die App im DMG Kennung und Signatur und legt die neue App neben die installierte. Erst wenn sie sich geschlossen hat, tauscht ein Skript die beiden und öffnet die neue. Geht etwas schief, bleibt die bisherige.

macOS verlangt «Dennoch öffnen» für Dateien, die ein Browser geladen und als «aus dem Internet» markiert hat. Was eine App selbst lädt, markiert macOS nicht, das ist bei allen Programmen so. Die App entfernt keine Markierung und ändert keine Sicherheitseinstellung. Vor dem ersten Start eines Updates schützt also die Prüfsumme, nicht macOS.

## Grenze

Setup und DMG sind nicht signiert. Die Prüfsumme schützt vor einer beschädigten oder unterwegs ausgetauschten Datei, nicht vor jemandem, der im GitHub-Konto selbst veröffentlichen kann. Darum gilt weiter: vor jeder Veröffentlichung auf fremden Code prüfen, und das Konto mit zwei Faktoren schützen.

## Verworfen

- Täglich selbst suchen: von Guy abgelehnt.
- Fertige Bibliothek (Velopack): ersetzt den Installer und brächte eine neue Abhängigkeit für einen Aufruf und einen Download.
- Nur den Download im Browser öffnen: Dann warnt Windows jedes Mal, und man installiert weiter von Hand.

## Teile

| Teil | Datei | Test |
| --- | --- | --- |
| Suchen, laden, prüfen, starten | `src/WrAssistent.Update/GithubUpdates.cs`, eigenes Projekt ohne Zugriff auf die Daten der App | `GithubUpdatesTests.cs`, mit nachgestelltem Netz |
| Seite | `UpdateModell.cs`, `UpdateAnsicht.axaml` | `UpdateTests.cs`, `BilderTests.cs` |
| Tausch auf dem Mac | `Mactausch.cs`, `mac-vorbereiten.sh`, `mac-tauschen.sh` | `MactauschTests.cs`, ganz nur auf einem Mac |
| Neustart nach dem Setup | `installer/setup.iss`, Schalter `/NEUSTART=ja` | `installer/pruefe.ps1` im GitHub-Lauf |

**Zu prüfende Grenzfälle:** offline, GitHub antwortet mit Fehler oder Unsinn, Prüfsumme fehlt oder ist falsch, Datei zu kurz oder zu lang, Abbruch während des Ladens, Setup lässt sich nicht starten.
