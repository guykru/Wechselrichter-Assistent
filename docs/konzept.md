# Konzept Wechselrichter-Assistent

26\. Dez. 2026

## Ziel und Umfang

Die App führt einen Solarinstallateur Schritt für Schritt durch die Konfiguration von Deye-Hybridwechselrichtern. Sie rechnet die Sollwerte aus, prüft bestehende Anlagen und erstellt ein Protokoll. Heute stellt er jedes Gerät von Hand ein, mit einer 11-seitigen PDF-Anleitung als Grundlage.

**Bestätigt**

- Lokal installierte Windows-App mit lokaler Datenbank und Backup
- Version 1 nur für Deye, weitere Hersteller später
- Technik: C#/.NET mit Avalonia
- Anlagenprüfung: Etappe 1 mit abgetippten, Etappe 2 mit ausgelesenen Werten
- Umsetzung in einem eigenen Projekt
- Die Fragen 1 bis 15 sind beantwortet, Stand 26.12.2026
- Wechselrichter: 12 und 15 kW Niedervolt, 20, 30 und 50 kW Hochvolt (Antwort 2), dazu 29.9 kW Hochvolt (26.12.2026)
- Batteriemodule: 5.1 und 16 kWh Niedervolt, 5.1 kWh Hochvolt (Antwort 2)
- Reihenfolge der 11 Schritte (Antwort 3)
- Rechner für den Ladestrom mit sichtbarer Formel (Antwort 5)
- Die Regeln der Anleitung dürfen verwendet werden (Antwort 7: grundsätzlich ja)
- Das Protokoll ist für den Installateur selbst (Antwort 8)
- Die App läuft auf einem Lenovo-Laptop mit Windows 11 (Antwort 9)

**Nicht in Version 1**

- Cloud, Benutzerkonten und mobile App
- Automatisches Ändern von Werten ohne Freigabe
- Auswertung von Verlaufsdaten und Stromtarifen
- Loxone, für die Deye-Steuerung nicht relevant

Die Oberfläche ist im [Mockup, Entwurf 3](https://claude.ai/artifact/NuSx6MvVHkVesB4cPZ3zo1#page-neu3) festgehalten.

## Etappen

Etappe 1 ist allein nutzbar und greift nicht auf das Gerät zu.

| Etappe | Inhalt | Fertig, wenn |
| --- | --- | --- |
| 0. Klären | Antworten des Installateurs, Regeln bereinigen | Alle Muss-Fragen sind beantwortet und die Regeln angepasst |
| 1. Geführt | Anlagen und Eckdaten, 11 Einrichtungsschritte, Prüfung mit abgetippten Werten, Fotos, PDF-Protokoll, Backup | Eine echte Anlage ist ohne die PDF-Anleitung eingerichtet und protokolliert |
| 2. Lesen | Gerät im LAN finden, Werte auslesen, Soll und Ist vergleichen, Prüfung mit ausgelesenen Werten | Ausgelesene Werte stimmen bei jedem unterstützten Modell mit dem Display überein |
| 3. Schreiben | Freigegebene Werte schreiben und zurücklesen | Jede Änderung ist gesichert, zurückgelesen und protokolliert |
| Später | Weitere Hersteller, Verlaufsdaten, Tarife | Eigenes Konzept |

Ein reiner Lesetest an einem Gerät läuft parallel zu Etappe 1. Er zeigt früh, ob Etappe 2 wie geplant möglich ist.

## Regeln für die Sollwerte

Die Regeln stammen aus «Einstellungen am Deye hybrid Wechselrichter», Version 8 vom 12.02.2025. Sie liegen in der App als versionierte Daten vor, damit sie ohne Umbau angepasst werden können.

| Einstellung | Niedervolt (50 V, 12 und 15 kW) | Hochvolt (20, 29.9, 30 und 50 kW) |
| --- | --- | --- |
| Batteriekapazität | Anzahl Module × 100 Ah bei 5.1 kWh; bei 16 kWh × 314 Ah (Datenblatt SE-F16, Typ offen) | Immer 100 Ah |
| Lade- und Entladestrom | 12 kW: 100 A bei 2 Modulen (PDF S. 2), 240 A bei 4 Modulen zu 5.1 kWh (Antwort 4). 15 kW, andere Modulzahlen und 16-kWh-Module per Rechner, Formel **offen** | 37 A bei 30 kW, 50 A bei 50 kW; 20 und 29.9 kW offen |
| Netzladung bei Inbetriebnahme | Wie im Betrieb | 10 A, danach auf den Betriebswert erhöhen |
| Nutzungszeiten | 12 %, das ganze Jahr gleich (Antwort 6) | Gleich |
| Batterie schwach | 10 %, mindestens 2 % unter den Nutzungszeiten | Gleich |
| Max Solarstrom | Leistung der direkt angeschlossenen Module in Wp | Gleich |
| Netzcode | EN50549\_1\_Switzerland | Gleich |
| Q1 und Q4 | 49 % bei cos φ 0.90, 43.6 % bei 0.92, 33 % bei 0.95 | Gleich |
| Signalinsel-Modus | Immer ein | Gleich |
| Modbus-Adresse | 01, nie 00 | Gleich |

Immer gleich sind auch: Netzladung ein, Null-Export an CT, Solar-Verkauf ein, Last zuerst, alle Haken bei «Netz» und alle Wochentage.

**Reihenfolge der 11 Schritte:** Sperre aufheben, Batterie, Netzladung, Batterie schwach, Arbeitsmodus, Nutzungszeiten, Wochentage, Netzcode, Cosinus phi, Signalinsel-Modus, Modbus-Adresse. Ist ein weiterer Wechselrichter angeschlossen, kommt der Schritt «Mikro-Inverter-Eingang aktivieren» dazu.

## Anlagenprüfung

Die App vergleicht eine bestehende Konfiguration mit denselben Regeln und macht begründete Vorschläge. Die Regeln sind fest und nachvollziehbar, ohne KI.

| Stufe | Beispiele |
| --- | --- |
| Sicherheit | Signalinsel-Modus aus, falscher Netzcode |
| Fehler | Kapazität passt nicht zur Modulzahl, Strom über dem Sollwert, «Batterie schwach» zu nahe an den Nutzungszeiten |
| Optimierung | Nutzungszeiten über 12 %, Strom unter dem Sollwert, Modbus-Adresse 00 |

- Jeder Vorschlag zeigt Ist, Soll, Grund, Wirkung und Menüpfad.
- Der Installateur nimmt an oder lehnt mit Begründung ab. Beides steht im Prüfbericht.
- Eckdaten wie Modulzahl, Wp und Vorgaben des Netzbetreibers gibt er selbst ein.
- Ein bewusst tiefer Ladestrom kann richtig sein, etwa wegen teurer Leistungsspitzen. Deshalb ist er kein Fehler.

## Technik, Daten und Sicherung

Gewählt ist C#/.NET mit Avalonia, weil die App jahrelang mit wenig Pflege laufen soll.

| Ansatz | Vorteil | Nachteil | Entscheid |
| --- | --- | --- | --- |
| C#/.NET mit Avalonia | Robuster Installer, auch auf dem Mac entwickelbar | Solarman-Protokoll selbst umsetzen | Gewählt |
| Python mit lokaler Oberfläche | Fertige Bibliotheken | Installer grösser und anfälliger | Verworfen |
| Electron/TypeScript | Freie Gestaltung | Grösste App, häufigere Sicherheitsupdates | Verworfen |

**Bausteine**

- **Kern:** Anlagen, Sollwerte, Prüfregeln und Protokoll, ohne Bezug zu einem Hersteller
- **Deye-Modul:** Menüpfade, Feldnamen, Grenzwerte und später Register pro Modell
- **Verbindung:** Solarman V5 und normales Modbus TCP, erst ab Etappe 2
- **Oberfläche:** nach Mockup, Entwurf 3

**Datenbank und Backup**

- Die Datenbank ist eine lokale SQLite-Datei. Sie liegt nie direkt in einem OneDrive-Ordner, nur die Backups dürfen dorthin.
- Backups laufen täglich beim Betrieb der App und per Knopf. Sie sind mit einem eigenen Passwort verschlüsselt.
- Die letzten 30 Backups und das letzte von jedem Monat bleiben erhalten. Backups mit mehr Anlagen als das neue löscht die App nicht. Jedes wird nach dem Schreiben geprüft.
- Vor dem Wiederherstellen sichert die App den aktuellen Stand.
- Ab Etappe 2 sichert sie die ausgelesenen Gerätewerte, ab Etappe 3 zwingend vor jeder Änderung.

**Zugang zum Gerät ab Etappe 2**

| Punkt | Quelle | Einstufung |
| --- | --- | --- |
| Der Logger nimmt Modbus-Befehle lokal über Port 8899 an | [pysolarmanv5, Protokoll](https://pysolarmanv5.readthedocs.io/en/stable/solarmanv5_protocol.html) | Unabhängig belegt, mehrere Projekte |
| Manche LAN-Logger sprechen direkt Modbus TCP | [pysolarmanv5](https://pypi.org/project/pysolarmanv5) | Angabe des Projekts und ein Forenbericht |
| Lesen und Schreiben bei Deye-Hybridgeräten ist möglich | [deye-controller](https://github.com/githubDante/deye-controller) | Angabe des Entwicklers |
| Neuere Logger können gesperrt sein, Freischaltung durch den Deye-Support, dann Port 502 | [Home-Assistant-Forum](https://community.home-assistant.io/t/home-assistant-deye-inverters-data-loggers/942625/18) | Einzelner Bericht |
| Register können je nach Gerät abweichen | [DIY Solar Forum](https://diysolarforum.com/threads/unable-to-write-register-over-modbus.72972/) | Einzelner Bericht |

Alle Angaben stammen aus einer Websuche vom 26.12.2026. Gelesen wurden die Suchauszüge, nicht die ganzen Seiten. Am Gerät ist nichts getestet.

**Sicherheitsregeln**

- Netzcode, Netzschutz und Signalinsel-Modus werden nur geprüft und nie von der App geschrieben.
- Schreiben ist nur für Modelle freigegeben, die am Gerät getestet sind.
- Der Logger wird nie per Portfreigabe ins Internet gestellt.

## Offene Punkte

Die Fragen sind beantwortet. Diese Punkte bleiben offen. Solange ein Sollwert offen ist, berechnet die App ihn nicht.

| Punkt | Warum wichtig | Nötig für |
| --- | --- | --- |
| Formel für den Ladestrom bei 15 kW, 16-kWh-Modulen und anderen Modulzahlen | Aus den Antworten geht nicht hervor, wie gerechnet wird | Etappe 1, nur diese Werte |
| Ladestrom bei 20 kW Hochvolt | Die Anleitung nennt nur 30 und 50 kW | Etappe 1, nur dieser Wert |
| 240 A bei 4 Modulen (entschieden) weicht von der Quelle ab | Deye empfiehlt 0.5 C, also 200 A | Hinweis im Protokoll |
| Genaue Typen der Wechselrichter und Batterien | Menünamen und Grenzwerte hängen davon ab | Etappe 1, Abnahme |
| Inhalt des Protokolls | Antwort 8 nennt nur den Empfänger | Etappe 1, Vorschlag im Plan |
| Netz-Signal ein ohne Generator | Laut Handbuch steuert es einen Generator | Etappe 1, Begründung |
| 100 Ah bei Hochvolt | Das Handbuch nennt das Feld «Reserved» | Etappe 1, Kontrolle am Gerät |
| Logger: LAN, teilweise noch WLAN; Typ unbekannt | Entscheidet, ob Auslesen möglich ist | Etappe 2 |
| Lesetest am 15-kW-Gerät im eigenen Haus, andere Modelle fehlen | Jedes Modell braucht einen Test | Etappe 2 |
