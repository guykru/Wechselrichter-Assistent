# Installation

Der Wechselrichter-Assistent läuft auf Windows 11 (64 Bit), dazu gibt es eine Version [für den Mac](#auf-dem-mac). Administratorrechte braucht es nicht, Internet nur für Updates und den Bereich «Cloud», die Laufzeit von .NET ist dabei.

## Installieren

1. [Setup herunterladen](https://github.com/guykru/Wechselrichter-Assistent/releases/latest/download/Wechselrichter-Assistent-Setup.exe) und doppelklicken. Der Link führt immer zur neusten veröffentlichten Version, ein Konto braucht es nicht.
2. Windows zeigt «Der Computer wurde durch Windows geschützt», denn die Datei ist nicht signiert. Auf «Weitere Informationen» klicken, dann auf «Trotzdem ausführen». Mach das nur, wenn du die Datei selbst aus der vereinbarten Quelle hast.
3. Auf Wunsch «Symbol auf dem Desktop anlegen» ankreuzen, «Weiter», dann «Installieren».
4. Danach steht die App im Startmenü unter «Wechselrichter-Assistent».

Fehlt «Trotzdem ausführen», verbietet eine Richtlinie des Rechners unsignierte Programme. Dann hilft nur, wer den Rechner verwaltet.

| Was | Wo |
| --- | --- |
| Programm | `%LOCALAPPDATA%\Programs\Wechselrichter-Assistent` |
| Kunden, Anlagen und Fotos | `%LOCALAPPDATA%\Wechselrichter-Assistent` |
| Backups | der Ordner, den du in der App wählst |
| Lizenzen Dritter | im Programmordner unter `Lizenzen` |

Einen Pfad mit `%LOCALAPPDATA%` öffnest du, indem du ihn in die Adresszeile des Explorers einfügst. Jedes Windows-Konto hat eigene Anlagen.

## Auf dem Mac

Für den Mac gibt es ein DMG, für Apple-Prozessoren (M1 oder neuer) ab macOS 14. Es liegt ab Version 1.9.0 bei den [Downloads](https://github.com/guykru/Wechselrichter-Assistent/releases/latest) neben dem Setup. Hauptversion bleibt Windows. Das Setup für Windows läuft auf dem Mac nicht.

1. Das DMG öffnen und «Wechselrichter-Assistent» auf «Programme» ziehen.
2. Die App starten. macOS lehnt den ersten Start ab, denn sie hat kein Zertifikat von Apple. Auf «Fertig» klicken.
3. In den Systemeinstellungen unter «Datenschutz & Sicherheit» nach unten scrollen, beim Wechselrichter-Assistenten auf «Dennoch öffnen» klicken und bestätigen. Mach das nur, wenn du die Datei selbst aus der vereinbarten Quelle hast.
4. Fragt macOS nach dem lokalen Netzwerk, erlauben. Sonst findet die App keinen Wechselrichter.

Kunden, Anlagen und Fotos liegen in `~/Library/Application Support/Wechselrichter-Assistent`, das Backup-Passwort, die Anmeldung bei «Cloud» und das Gerätepasswort im Schlüsselbund. Unter «Datenschutz» prüft die App FileVault statt der Geräteverschlüsselung.

Ab Version 1.9.0 geht ein Update in der App unter «Update», wie unter Windows. Die App muss dafür im Ordner «Programme» liegen. Von Hand: die App beenden und die neue Version aus dem DMG auf «Programme» ziehen, «Ersetzen», danach Schritt 2 und 3 nochmals.

Nach einem Update fragt macOS nach dem Schlüsselbund, je einmal für das Backup-Passwort, die Anmeldung bei «Cloud» und das Gerätepasswort: Mac-Passwort eingeben und «Immer erlauben». Lehnst du ab, verlangt die App die Angabe neu.

## Erster Start

Richte zuerst das Backup ein, sonst liegen deine Anlagen nur auf diesem Laptop.

1. In der Kopfzeile «Backup» öffnen.
2. Zielordner wählen: ein USB-Stick, ein NAS oder ein OneDrive-Ordner. Ein gewöhnlicher Ordner auf demselben Laufwerk hilft nicht, wenn der Laptop kaputtgeht.
3. Passwort mit mindestens 10 Zeichen festlegen, am besten ein ganzer Satz.
4. «Speichern und jetzt sichern».

**Bewahre das Passwort ausserhalb des Laptops auf.** Ohne Passwort lässt sich kein Backup öffnen, und niemand kann es zurückholen. Danach sichert die App täglich, sobald sie läuft, und behält die letzten 30 Backups, dazu das letzte von jedem Monat.

Ein altes Backup löscht die App nur, wenn das neue mindestens so viele Anlagen enthält. Wie viele es sind, steht im Dateinamen, etwa `wra-20260615-120000-anlagen-12.wrsicherung`. Benenne die Dateien darum nicht um. Sichern zwei Laptops, gib jedem einen eigenen Ordner.

Fehlt der USB-Stick beim täglichen Backup, versucht es die App am selben Tag noch einmal, sobald er steckt.

Meldet die App beim Start «Die Daten lassen sich nicht lesen», wähle dort «Aus einem Backup wiederherstellen». Die beschädigten Daten bleiben als Kopie im Datenordner.

## Kundendaten schützen

Backups sind immer mit deinem Passwort verschlüsselt. Die Daten auf dem Laptop selbst schützt Windows, wenn die Festplatte verschlüsselt ist. Ob das so ist, steht in der App unter «Datenschutz». Ist die Verschlüsselung aus, erscheint auf der Startseite eine Warnung.

1. In der App «Datenschutz» öffnen, dann «Windows-Einstellungen öffnen».
2. «Geräteverschlüsselung» einschalten. Dafür braucht es ein Konto mit Administratorrechten.
3. Den Wiederherstellungsschlüssel ausserhalb des Laptops aufbewahren. Ohne ihn sind die Daten nach manchen Reparaturen verloren.

Fehlt «Geräteverschlüsselung», kann dieser Laptop es nicht oder es wird an anderer Stelle verwaltet. Dann hilft, wer den Rechner eingerichtet hat.

Ein gespeichertes PDF hat kein Passwort. Prüfe vor dem Weitergeben, an wen es geht.

## Gerätepasswort

Der Wechselrichter verlangt ein Passwort, bevor sich etwas einstellen lässt. Es steht in der Anleitung, die App bringt es nicht mit. Tippe es einmal ein, entweder in der Einrichtung bei Schritt 1 oder unter «Einstellungen». Danach zeigt es die App bei Schritt 1 jeder Anlage. Bei den anderen Schritten hilft «Gerätepasswort anzeigen», falls sich das Gerät inzwischen wieder gesperrt hat.

Es liegt geschützt auf diesem Laptop und nicht im Backup. Auf einem neuen Rechner tippst du es darum nochmals ein.

## Offene Werte

Für einige Kombinationen hat die App keinen bestätigten Wert aus der Anleitung, etwa für den Ladestrom bei 15 kW Niedervolt. Dann fragt sie in der Einrichtung, was du einstellst. Bestätigst du den Schritt, merkt sie sich den Wert und schlägt ihn bei der nächsten Anlage mit demselben Modell, demselben Batteriemodul und derselben Anzahl Module vor. Eingetragen wird er erst, wenn du auf «Übernehmen» klickst, und er bleibt als «offen» gekennzeichnet. Was die App vom Gerät gelesen hat, steht nur daneben: Ein Wert ab Werk ist keine Empfehlung.

Alle diese Werte stehen unter «Einstellungen» bei «Eigene Standardwerte». Dort kannst du sie ändern und löschen. Auf der Seite «Anlage» zeigt «Gemerkte Werte ansehen» die Werte zu dieser Kombination. Sie sind auch im Backup.

## Gerät auslesen

Der Laptop muss im gleichen Netz sein wie der Wechselrichter. Fragt Windows bei der ersten Suche nach dem Netzzugriff, für private Netze erlauben. Die App liest nur und ändert am Wechselrichter nichts.

Ist das Gerät verbunden, zeigt der Reiter «Geräteinfo» Firmware, Zustand, Meldungen, Zähler, Batterie und Netz. Diese Werte sind noch an keinem echten Gerät bestätigt, vergleiche sie beim ersten Mal mit dem Display.

## Erinnerungen

Auf der Seite eines Kunden notierst du, woran du ab einem Tag wieder denken willst, etwa eine Kontrolle. Ist der Tag da, steht die Erinnerung auf der Startseite unter «Fällig». Die App meldet sich nur, wenn sie offen ist.

In der Einrichtung stellt «Später, und ab morgen daran erinnern» einen Schritt zurück und legt die Erinnerung gleich an. Das geht, wenn die Anlage einen Kunden hat.

## Einstellungen

- **Firmendaten:** Name, Adresse, Telefon und Logo stehen oben auf der ersten Seite jedes neuen PDF. Was leer bleibt, fehlt dort. Schon gespeicherte PDF ändern sich nicht. Die Firmendaten sind im Backup.
- **Eigene Standardwerte:** siehe «Offene Werte».
- **Ansicht:** hell oder dunkel, dazu drei Schriftgrössen.
- **PDF ablegen:** Mit einem festen Ordner speichert die App jedes PDF dort, ohne zu fragen. Gibt es den Namen schon, bekommt die neue Datei eine Nummer. Ist der Ordner nicht erreichbar, fragt die App nach dem Ort. Für den Dateinamen gibt es drei Formen.

Ansicht, Ordner und Dateiname gelten nur auf diesem Laptop und sind nicht im Backup. Nach einem Umzug auf einen zweiten Rechner stellst du sie dort neu ein.

## Demo-Modus

Zum Zeigen und Ausprobieren gibt es unter «Einstellungen» den Demo-Modus. Die App öffnet dann eigene Daten mit erfundenen Kunden, Anlagen und einem simulierten Wechselrichter. Oben steht auf jeder Seite ein gelbes Band.

Die echten Daten bleiben unverändert. So lange macht das tägliche Backup Pause, und «Cloud», «Backup», «Datenschutz» und «Update» sind gesperrt. Mit «Demo-Modus beenden» im Band geht es zurück, dabei werden die Demo-Daten gelöscht. Der Modus bleibt auch nach einem Neustart an, bis du ihn beendest.

## Menünamen bestätigen

Steht in der Einrichtung «Menüname noch nicht am Gerät bestätigt», vergleiche Menü und Felder mit dem Display. Stimmt alles, klicke auf «Stimmt so am Display». Das gilt für alle Anlagen mit diesem Modell und lässt sich mit «Stimmt nicht mehr» zurücknehmen.

## Update

1. In der Kopfzeile «Update» öffnen und «Nach Update suchen» drücken. Dafür braucht der Laptop Internet.
2. Gibt es eine neue Version, «Herunterladen und installieren» drücken und auf der Seite bleiben.
3. Die App schliesst sich, wird ersetzt und öffnet sich wieder. Anlagen, Fotos und Einstellungen bleiben.

Von selbst sucht die App nie. Sie fragt GitHub nur nach der neusten Version und schickt nichts über Kunden, Anlagen oder Geräte.

Fehlt «Update» in der Kopfzeile oder klappt es nicht, geht es von Hand: das neue Setup herunterladen und starten, gleich wie beim ersten Mal. Vorher nichts deinstallieren.

Ab der Version mit Kunden stehen die bisherigen Anlagen auf der Startseite unter «Noch ohne Kunde». Mit «Kunde zuordnen» gibst du jeder ihren Kunden, das eilt nicht. Bevor die App die Daten umstellt, legt sie im Datenordner unter `vor-umstellung` eine Kopie der Datenbank an. Diese Kopie ist nicht mit einem Passwort geschützt. Läuft alles, löschst du sie unter «Datenschutz».

Meldet die App nach dem Update «Deine Daten sind noch im alten Stand», ist nichts verloren. Schaffe Platz auf der Festplatte und starte sie nochmals. Geht es weiterhin nicht, installiere die vorherige Version, sie öffnet die unveränderten Daten.

Die Kopie brauchst du nur, wenn du nach einem gelungenen Update zur vorherigen Version zurückwillst. Was du seither eingegeben hast, fehlt dann:

1. Zuerst ein Backup machen, dann die App schliessen.
2. In `%LOCALAPPDATA%\Wechselrichter-Assistent` die Datei `daten.db` in `daten-neu.db` umbenennen. Liegen `daten.db-wal` und `daten.db-shm` daneben, läuft die App noch.
3. Aus `vor-umstellung` die Datei `stand-….db` mit dem neusten Datum in den Datenordner kopieren und in `daten.db` umbenennen. Die Fotos bleiben, wo sie sind.
4. Die vorherige Version installieren und prüfen, ob alles da ist.
5. `daten-neu.db` löschen, sobald du sie nicht mehr brauchst. Sie hat kein Passwort.

Schliesse die App vorher selbst. Ist sie noch offen, schliesst der Installer sie, und eine angefangene, noch nicht bestätigte Eingabe geht verloren.

Installiere sonst keine ältere Version über eine neuere. Kennt sie die Daten nicht, öffnet sie sie nicht, verändert aber auch nichts. Dann die neue Version wieder installieren.

## Deinstallieren

Die App schliessen, dann in Windows unter «Einstellungen», «Apps», «Installierte Apps» den «Wechselrichter-Assistenten» deinstallieren.

Anlagen, Fotos und Backups bleiben. Installierst du die App wieder, sind die Anlagen wieder da. Willst du auch die Daten löschen, etwa bevor du den Laptop weitergibst, lösche danach `%LOCALAPPDATA%\Wechselrichter-Assistent` von Hand. Das lässt sich nicht rückgängig machen, prüfe also zuerst, ob ein aktuelles Backup da ist.

## Auf einen zweiten Rechner umziehen

1. Auf dem alten Rechner unter «Backup» jetzt sichern.
2. Die neuste Datei `wra-….wrsicherung` auf den neuen Rechner bringen, etwa mit dem USB-Stick.
3. Auf dem neuen Rechner die App installieren und «Backup» öffnen.
4. Unter «Frühere Stände» «Andere Datei wählen», die Datei auswählen, das Backup-Passwort eingeben und «Sicherung öffnen».
5. Anzahl Anlagen prüfen, dann «Stand wiederherstellen».
6. Zielordner und Passwort auch auf dem neuen Rechner einrichten.

Wiederherstellen ersetzt alles, was auf dem neuen Rechner schon erfasst ist. Vom vorherigen Stand bleibt eine Kopie im Datenordner. Zwei Rechner gleichen sich nicht ab: Arbeite danach nur noch auf einem weiter.

## Prüfen, ob alles vollständig ist

Der Selbsttest prüft Regeln, Schriften, Bilder, Datenbank, PDF und Sicherung. Er arbeitet in einem eigenen Ordner und rührt deine Daten nicht an. In PowerShell:

```powershell
$app = "$env:LOCALAPPDATA\Programs\Wechselrichter-Assistent\WrAssistent.App.exe"
Start-Process $app -ArgumentList '--selbsttest', "`"$env:TEMP\selbsttest.log`"" -Wait
Get-Content "$env:TEMP\selbsttest.log" -Encoding utf8
```

Am Schluss steht «Selbsttest bestanden».

## Checkliste für die Abnahme

- [ ] Installiert ohne Administratorrechte, die App startet aus dem Startmenü.
- [ ] Der Selbsttest ist bestanden.
- [ ] Backup eingerichtet, das Passwort ist ausserhalb des Laptops notiert.
- [ ] Eine Anlage erfasst, mindestens einen Schritt bestätigt und ein Foto angefügt.
- [ ] App geschlossen und neu gestartet: Es geht beim gleichen Schritt weiter.
- [ ] Protokoll als PDF erstellt und geöffnet, Werte und Foto stimmen.
- [ ] Backup von Hand ausgelöst und auf einem zweiten Rechner wiederhergestellt, Anlage und Foto sind da.
- [ ] «Datenschutz» zeigt dasselbe wie Windows unter «Geräteverschlüsselung».
- [ ] Installer nochmals ausgeführt: Die Anlagen sind noch da.

## Installer bauen

Jeder Push auf `etappe-1`, der den Code betrifft, baut und prüft den Installer im Lauf «Installer» auf GitHub. Von Hand geht es unter Windows mit PowerShell 7, dem .NET-SDK und Inno Setup 6: `installer/baue.ps1`.

Das DMG für den Mac baut und prüft der Lauf «Mac-Installer», von Hand auf einem Mac mit `installer/mac/baue.sh`.

Zum Veröffentlichen eines geprüften Setups `freigabe/setup.json` ändern: Version, Commit, Nummer und SHA-256 des Artefakts aus dem Lauf «Installer». Der Lauf «Setup veröffentlichen» prüft die Angaben und legt genau diese Datei als Download ab. Für das DMG kommt ein Abschnitt `"mac": { "artefakt": …, "sha256": "…" }` dazu, mit dem Artefakt aus dem Lauf «Mac-Installer» zum selben Commit. Er darf auch später folgen.

Kommt ein Paket dazu oder ändert sich eine Version, bricht der Bau ab, bis Version und Lizenz in `installer/lizenzen/verzeichnis.json` geprüft und eingetragen sind.
