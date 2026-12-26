# Etappe 1: Umsetzungsplan Wechselrichter-Assistent

26\. Dez. 2026

**Status: Von Guy freigegeben am 26.12.2026.**

> **Für Agenten:** Pflicht-Skill superpowers:subagent-driven-development oder superpowers:executing-plans, Aufgabe für Aufgabe. Regeln, Datenbank und Backup mit superpowers:test-driven-development. Vor jedem «fertig» superpowers:verification-before-completion.

**Ziel:** Der Installateur richtet eine echte Deye-Anlage ohne die PDF-Anleitung ein, prüft sie und erstellt ein PDF-Protokoll, alles lokal auf seinem Laptop.

**Aufbau:** Der Kern kennt Anlagen, Sollwerte und Vorschläge, aber keinen Hersteller. Das Deye-Modul liefert Regeln als versionierte JSON-Daten und rechnet damit. Datenbank, Backup, PDF und Oberfläche sind eigene Projekte.

**Technik:** C# mit .NET 10 (LTS, Support bis 14.11.2028), Avalonia 12, SQLite (Microsoft.Data.Sqlite), PDFsharp-MigraDoc 6.2.4, xUnit, Avalonia.Headless, Inno Setup.

**Grundlage:** [Konzept](https://claude.ai/artifact/WVLAiLk3hHVDv7jkyS3fC6), [Antworten 1 bis 15](https://claude.ai/artifact/ANMj79BVU5P68HR1dufnXN), [englische Menünamen](https://claude.ai/artifact/49g2hDY7oQ8dZXDkUJTPiJ), PDF-Anleitung V8. Antworten gelten vor dem Konzept, das Konzept vor dem Mockup.

## Was du mit der Freigabe entscheidest

1. **Inhalt des Protokolls** (Antwort 8 nennt nur den Empfänger): Anlage, Ort, Datum, Modell, Seriennummer, Firmware, Batterietyp und Modulzahl, alle Soll- und Ist-Werte mit Quelle, Abweichungen mit Begründung, Fotos, offene Punkte, Regelversion.
2. **Ablage des Codes:** ein privates GitHub-Repository «wechselrichter-assistent». Dort entsteht auch der Windows-Installer. Angelegt wird es erst nach deinem Ja.
3. **Backup-Ziel:** Die App schreibt nur verschlüsselt in einen Ordner deiner Wahl, auch in einen OneDrive-Ordner. Sie spricht selbst nie mit einer Cloud.
4. **Installer ohne Signatur:** Windows zeigt beim ersten Start eine Warnung. Ein Zertifikat kostet Geld und ist nicht eingeplant.

## Was offen bleibt

Diese Punkte blockieren den Bau nicht. Die App zeigt «offen» und rechnet dort nicht, der Installateur tippt den Wert selbst ein.

| Punkt | Verhalten bis zur Klärung |
| --- | --- |
| Formel für den Ladestrom bei 15 kW, 16-kWh-Modulen und anderen Modulzahlen | Kein Sollwert, Eingabe von Hand, Vermerk im Protokoll |
| Ladestrom bei 20 kW Hochvolt | Gleich |
| Genaue Gerätetypen | Auswahl nach Leistung, Typ als Freitext, Menünamen «offen» |
| Netz-Signal ein ohne Generator | Sollwert «ein» mit Hinweis auf den Widerspruch zum Handbuch |
| Neues Design | Die Aufgaben 11 bis 13 starten erst, wenn der neue Entwurf freigegeben ist |

## Globale Vorgaben

- Etappe 1 enthält keinen Code, der mit einem Gerät spricht. Kein Netzwerkzugriff, keine Telemetrie.
- Jeder Sollwert hat eine Quelle und einen Status, «bestätigt» oder «offen». Ohne Quelle lädt die App die Regeln nicht.
- Unbekanntes Modell: warnen, keine Sollwerte.
- Netzcode, Netzschutz und Signalinsel-Modus werden nur geprüft.
- Oberfläche deutsch mit Schweizer Rechtschreibung (ss statt ß), Gerätenamen englisch.
- Keine Passwörter und keine echten Kundendaten in Code, Tests, Repository oder Chat. Auch das Gerätepasswort steht nur als «laut Anleitung».
- PDFsharp-MigraDoc bleibt fest auf 6.2.4 (MIT). Version 6.5.1 steht auf NuGet unter AGPL.
- Schriften liegen in der App. Nichts wird aus dem Internet geladen.
- Regeländerungen erhöhen die Regelversion. Alte Protokolle behalten ihre Version.

## Heikle Fälle

Diese fünf Fälle nennt das Konzept nicht ausdrücklich. Jeder hat einen Test in der genannten Aufgabe.

1. Eingaben wie «43,6», «43.6» oder «−43.6» mit langem Minus werden gleich verstanden (Aufgabe 5).
2. Der Laptop geht mitten in der Einrichtung aus. Danach geht es beim gleichen Schritt weiter (Aufgabe 6).
3. Der USB-Stick fehlt beim täglichen Backup. Die App meldet es und zeigt nie «Alles gesichert» (Aufgabe 8).
4. Falsches Passwort oder beschädigte Datei beim Wiederherstellen. Die aktuellen Daten bleiben unverändert (Aufgabe 9).
5. Lange Namen, Umlaute und Zeichen wie «/» im Anlagenamen. PDF und Dateiname bleiben lesbar und gültig (Aufgabe 10).

## Dateien

| Projekt | Verantwortung |
| --- | --- |
| src/WrAssistent.Kern | Modelle.cs, IHerstellerModul.cs, Zahleneingabe.cs |
| src/WrAssistent.Deye | regeln/deye-regeln.json, Regelleser.cs, DeyeModul.cs, Rechner.cs, Schritte.cs, Pruefer.cs |
| src/WrAssistent.Daten | Datenbank.cs, Migrationen/, AnlagenSpeicher.cs, FotoSpeicher.cs, Sicherung.cs, Wiederherstellung.cs |
| src/WrAssistent.Protokoll | ProtokollErsteller.cs, Schrift/ |
| src/WrAssistent.App | Avalonia-Oberfläche: Ansichten/, AnsichtModelle/ |
| tests/ | Je ein Testprojekt pro Projekt oben |
| installer/ | setup.iss |

## Aufgabe 1: Grundgerüst und Modelle

**Dateien:** `WrAssistent.sln`, alle Projekte gemäss Tabelle, `src/WrAssistent.Kern/Modelle.cs`, `src/WrAssistent.Kern/IHerstellerModul.cs`, `tests/WrAssistent.Kern.Tests/AbhaengigkeitTests.cs`, `.github/workflows/test.yml`, `docs/plan-etappe-1.md` (Export dieses Plans)

**Liefert:**

```csharp
enum Batterieart { Niedervolt, Hochvolt }
enum RegelStatus { Bestaetigt, Offen }
enum Stufe { Sicherheit, Fehler, Optimierung }
record Quelle(string Dokument, string Stelle);
record Modell(string Id, string Name, int LeistungKw, Batterieart Art, int GeraeteMaxA);
record Batterietyp(string Id, string Name, Batterieart Art, int KapazitaetAh);
record Eckdaten(string ModellId, string BatterieId, int Module, int Wp,
    decimal? CosPhi, bool WeitererWechselrichter, bool Generator);
// Wert ist null, wenn der Sollwert offen ist. Zahlen mit Punkt, z. B. "43.6".
record Sollwert(string Id, string? Wert, string? Einheit, RegelStatus Status,
    Quelle Quelle, string? Formel);
record Hinweis(string Code, string Text);
record Sollwertsatz(string Regelversion, IReadOnlyList<Sollwert> Werte,
    IReadOnlyList<Hinweis> Hinweise);
record Feld(string Name, string SollwertId);
record Schritt(int Nr, string Id, string Titel, string Menue, string Seite,
    IReadOnlyList<Feld> Felder, string Grund, bool Sicherheitsrelevant);
record Vorschlag(string SollwertId, Stufe Stufe, string Ist, string Soll,
    string Grund, string Wirkung, string Menuepfad);
record Pruefergebnis(IReadOnlyList<Vorschlag> Vorschlaege,
    IReadOnlyList<string> NichtGeprueft);

interface IHerstellerModul {
    string Regelversion { get; }
    IReadOnlyList<Modell> Modelle { get; }
    IReadOnlyList<Batterietyp> Batterien { get; }
    Sollwertsatz Berechne(Eckdaten e);
    IReadOnlyList<Schritt> Schritte(Eckdaten e);
    Pruefergebnis Pruefe(Eckdaten e, IReadOnlyDictionary<string, string> ist);
}
```

- [ ] Test `Kern_kennt_keinen_Hersteller`: Die Assembly `WrAssistent.Kern` verweist auf keine andere `WrAssistent`-Assembly.
- [ ] Test `Kein_Netzwerkcode`: Keine eigene Assembly verweist auf `System.Net.Http` oder `System.Net.Sockets`.
- [ ] `dotnet test` ausführen, beide Tests schlagen fehl.
- [ ] Projekte und Typen anlegen, Zielframework `net10.0`, Warnungen gelten als Fehler.
- [ ] `dotnet test` ausführen, alles grün. Der GitHub-Lauf testet auf `windows-latest`.
- [ ] Commit «Grundgerüst und Modelle».

## Aufgabe 2: Regeln als versionierte Daten

**Dateien:** `src/WrAssistent.Deye/regeln/deye-regeln.json` (eingebettet), `src/WrAssistent.Deye/Regelleser.cs`, `tests/WrAssistent.Deye.Tests/RegelleserTests.cs`

**Liefert:** `static Regelwerk Regelleser.Lade(Stream json)`, wirft `RegelFehler` mit der Id der fehlerhaften Regel. `Regelwerk` hat `Version`, `Modelle`, `Batterien` und `Regeln`.

**Inhalt, Version «1.0»:**

| Id | Wert | Quelle |
| --- | --- | --- |
| batterie.kapazitaet | Niedervolt: Module × Ah des Moduls; Hochvolt: 100 | PDF S. 2 |
| batterie.ladestrom, batterie.entladestrom | Tabelle in Aufgabe 3 | PDF S. 2, Antwort 4 |
| batterie.typ | Lithium | PDF S. 2 |
| batterie.aktivieren | aus | PDF S. 2 |
| netzladung.aktiv | ein | PDF S. 2 |
| netzladung.strom.inbetriebnahme | Niedervolt wie Ladestrom, Hochvolt 10 | PDF S. 2 |
| netzladung.strom.betrieb | wie Ladestrom | PDF S. 2 |
| netzsignal | ein | Antwort 14 |
| batterie.schwach | 10 | PDF S. 3 |
| arbeitsmodus | Zero Export To CT | PDF S. 4 |
| solarverkauf | ein | PDF S. 4 |
| lastzuerst | ein | PDF S. 4 |
| solar.max | Wp der direkt angeschlossenen Module | PDF S. 4 |
| nutzungszeiten.soc | 12 | PDF S. 5, Antwort 6 |
| nutzungszeiten.netz | alle ein | PDF S. 5 |
| wochentage | alle ein | PDF S. 5 |
| netzcode | EN50549\_1\_Switzerland | PDF S. 6 |
| netz.phase | 0/240/120 | PDF S. 6 |
| netz.spannung | 230/400 | PDF S. 6 |
| pf | 1.000 | PDF S. 6 |
| qu.aktiv | ein | PDF S. 7 |
| qu.q1 | 0.90: 49; 0.92: 43.6; 0.95: 33 | PDF S. 7 |
| qu.q4 | 0.90: -49; 0.92: -43.6; 0.95: -33 | PDF S. 7, Minus bei 0.90 und 0.95 abgeleitet |
| signalinsel | ein | PDF S. 8 |
| modbus.adresse | 01 | PDF S. 9 |

Modelle: `lv-12` (240 A), `lv-15` (280 A), `hv-20`, `hv-30`, `hv-50` (je 50 A). Die Ampere sind Gerätegrenzen aus den Deye-Unterlagen, keine Sollwerte. Batterien: `lv-5` mit 100 Ah, `lv-16` mit 314 Ah (Status offen, Typ nicht bestätigt), `hv-5` mit 100 Ah.

- [ ] Test `Eingebettete_Regeln_laden`: Version ist «1.0», 5 Modelle, 3 Batterien.
- [ ] Test `Regel_ohne_Quelle_wird_abgelehnt`: `RegelFehler` nennt die Id.
- [ ] Test `Doppelte_Id_wird_abgelehnt`.
- [ ] Test `Unbekannter_Status_wird_abgelehnt`.
- [ ] Tests ausführen, sie schlagen fehl. JSON und Regelleser schreiben. Tests grün. Commit «Deye-Regeln 1.0».

## Aufgabe 3: Rechner für die Sollwerte

**Dateien:** `src/WrAssistent.Deye/Rechner.cs`, `src/WrAssistent.Deye/DeyeModul.cs`, `tests/WrAssistent.Deye.Tests/RechnerTests.cs`

**Nutzt:** `Regelwerk`. **Liefert:** `DeyeModul.Berechne(Eckdaten)` und `static int StromNachFormel(decimal cRate, int kapazitaetAh, int geraeteMaxA)`, abgerundet auf ganze Ampere.

- [ ] Test `Ladestrom_aus_Tabelle`, Laden und Entladen gleich:

| Modell | Batterie | Module | Kapazität | Ladestrom | Status |
| --- | --- | --- | --- | --- | --- |
| lv-12 | lv-5 | 2 | 200 | 100 | bestätigt |
| lv-12 | lv-5 | 4 | 400 | 240 | bestätigt |
| lv-12 | lv-5 | 3 | 300 | kein Wert | offen |
| lv-12 | lv-16 | 1 | 314 | kein Wert | offen |
| lv-15 | lv-5 | 4 | 400 | kein Wert | offen |
| hv-20 | hv-5 | 8 | 100 | kein Wert | offen |
| hv-30 | hv-5 | 8 | 100 | 37 | bestätigt |
| hv-50 | hv-5 | 12 | 100 | 50 | bestätigt |

- [ ] Test `Vier_Module_zeigen_Widerspruch`: `lv-12` mit 4 `lv-5` liefert den Hinweis `STROM_UEBER_EMPFEHLUNG` mit «Deye empfiehlt 0.5 C, also 200 A».
- [ ] Test `Netzladung_Hochvolt`: `hv-30` startet mit 10 und hat im Betrieb 37.
- [ ] Test `StromNachFormel`: (0.5, 400, 280) ergibt 200; (0.5, 628, 280) ergibt 280; (0.5, 314, 240) ergibt 157. Die Formel ist bereit, wird aber erst nach dem Entscheid mit den offenen Fällen verbunden.
- [ ] Test `Unbekanntes_Modell`: Keine Werte, Hinweis `MODELL_UNBEKANNT`.
- [ ] Test `Batterie_passt_nicht_zum_Modell`: `hv-30` mit `lv-5` liefert keine Werte und `BATTERIE_PASST_NICHT`.
- [ ] Test `Generator_warnt`: Hinweis `GENERATOR_NICHT_ABGEDECKT`.
- [ ] Test `Null_Module_wird_abgelehnt`: `ArgumentException`.
- [ ] Test `CosPhi`: 0.92 ergibt 43.6 und -43.6; ohne Angabe sind `qu.q1` und `qu.q4` offen.
- [ ] Tests ausführen, sie schlagen fehl. Rechner schreiben. Tests grün. Commit «Rechner für Sollwerte».

## Aufgabe 4: Die 11 Schritte

**Dateien:** `src/WrAssistent.Deye/Schritte.cs`, `src/WrAssistent.Deye/regeln/deye-schritte.json`, `tests/WrAssistent.Deye.Tests/SchritteTests.cs`

**Liefert:** `DeyeModul.Schritte(Eckdaten)`. Menünamen und Felder stammen aus der Liste der englischen Menünamen, die Begründungen aus der PDF.

- [ ] Test `Reihenfolge`: sperre, batterie, netzladung, batterie-schwach, arbeitsmodus, nutzungszeiten, wochentage, netzcode, cosphi, signalinsel, modbus.
- [ ] Test `Weiterer_Wechselrichter`: 12 Schritte, `mikro-inverter` steht direkt vor `signalinsel`.
- [ ] Test `Hochvolt_erinnert_an_Netzladung`: Letzter Schritt ist `netzladung-erhoehen` mit `netzladung.strom.betrieb`. Bei Niedervolt fehlt er.
- [ ] Test `Signalinsel_zeigt_beide_Namen`: Die Felder enthalten «Neutral to earth bonding» und «Signal island mode».
- [ ] Test `Sicherheitsrelevant`: genau `netzcode` und `signalinsel`.
- [ ] Test `Kein_Passwort`: Schritt `sperre` enthält «laut Anleitung» und keine vierstellige Zahl.
- [ ] Test `Jedes_Feld_hat_einen_Sollwert`: Jede `SollwertId` kommt in `Berechne` vor, ausser in `sperre` und `mikro-inverter`.
- [ ] Tests ausführen, sie schlagen fehl. Schritte schreiben. Tests grün. Commit «Einrichtungsschritte».

## Aufgabe 5: Anlagenprüfung

**Dateien:** `src/WrAssistent.Kern/Zahleneingabe.cs`, `src/WrAssistent.Deye/Pruefer.cs`, `tests/WrAssistent.Kern.Tests/ZahleneingabeTests.cs`, `tests/WrAssistent.Deye.Tests/PrueferTests.cs`

**Liefert:** `static bool Zahleneingabe.Lies(string text, out decimal wert)` und `DeyeModul.Pruefe(...)`. Vorschläge sind sortiert: Sicherheit, Fehler, Optimierung.

- [ ] Test `Zahleneingabe`: «43,6», «43.6» und « 43.6 % » ergeben 43.6. «−43.6» mit langem Minus ergibt -43.6. «abc» und leer ergeben `false`.
- [ ] Test `Stufen`, Anlage `lv-12` mit 4 `lv-5` und cos φ 0.92:

| Eingabe | Erwartet |
| --- | --- |
| signalinsel aus | Sicherheit |
| netzcode General Standard | Sicherheit |
| batterie.kapazitaet 200 | Fehler, Soll 400 |
| batterie.ladestrom 250 | Fehler, Soll 240 |
| batterie.ladestrom 100 | Optimierung, Soll 240 |
| batterie.schwach 11, nutzungszeiten.soc 12 | Fehler, Abstand unter 2 % |
| batterie.schwach 10, nutzungszeiten.soc 12 | Kein Vorschlag |
| nutzungszeiten.soc 30 | Optimierung, Soll 12 |
| qu.q4 43.6 | Fehler, Vorzeichen |
| modbus.adresse 00 oder 0 | Optimierung, Soll 01 |
| modbus.adresse 02 | Kein Vorschlag |

- [ ] Test `Hochvolt_noch_auf_10_A`: `hv-30` mit `netzladung.strom.betrieb` 10 ergibt eine Optimierung mit Soll 37.
- [ ] Test `Offener_Sollwert_wird_nicht_beurteilt`: `lv-15` mit Ladestrom 200 steht in `NichtGeprueft`, nicht in `Vorschlaege`.
- [ ] Test `Fehlende_Eingabe_ist_nicht_gut`: Fehlt `netzcode`, steht er in `NichtGeprueft`.
- [ ] Tests ausführen, sie schlagen fehl. Prüfer schreiben. Tests grün. Commit «Anlagenprüfung».

## Aufgabe 6: Datenbank

**Dateien:** `src/WrAssistent.Daten/Datenbank.cs`, `src/WrAssistent.Daten/Migrationen/001_start.sql`, `src/WrAssistent.Daten/AnlagenSpeicher.cs`, `tests/WrAssistent.Daten.Tests/AnlagenSpeicherTests.cs`

**Liefert:**

```csharp
enum Anlagenart { Neu, Bestand }
enum Schrittstand { Offen, Erledigt, Spaeter }
enum Entscheid { Offen, Angenommen, Abgelehnt }
record Anlage(Guid Id, string Name, string Ort, Anlagenart Art, Eckdaten Eckdaten,
    string Geraetetyp, string Seriennummer, string Firmware, DateTimeOffset Geaendert);
record Istwert(Guid AnlageId, string SollwertId, string Wert, DateTimeOffset Zeit);
record Entscheidung(Guid AnlageId, string SollwertId, Entscheid Entscheid, string Begruendung);

class Datenbank { static Datenbank Oeffne(string pfad); int SchemaVersion { get; } }
class AnlagenSpeicher {
    AnlagenSpeicher(Datenbank db);
    IReadOnlyList<Anlage> Alle();
    void Speichere(Anlage a);
    void Loesche(Guid id);
    void SetzeSchritt(Guid anlageId, string schrittId, Schrittstand stand);
    IReadOnlyDictionary<string, Schrittstand> Schritte(Guid anlageId);
    void SpeichereIstwert(Istwert w);
    IReadOnlyList<Istwert> Istwerte(Guid anlageId);
    void SpeichereEntscheidung(Entscheidung e);
    IReadOnlyList<Entscheidung> Entscheidungen(Guid anlageId);
}
```

Pfad in der App: `%LOCALAPPDATA%\Wechselrichter-Assistent\daten.db`, nie in einem OneDrive-Ordner. SQLite mit WAL und eingeschalteten Fremdschlüsseln. Die Klasse Einstellungen speichert Zielordner und Zeit der letzten erfolgreichen Sicherung: string? Lies(string schluessel), void Setze(string schluessel, string wert).

- [ ] Test `Anlage_speichern_und_laden`: Alle Felder kommen gleich zurück, auch `CosPhi` 0.92 und ohne Wert.
- [ ] Test `Fortschritt_ueberlebt_Neustart`: Schritt `batterie` auf Erledigt, Datenbank ohne sauberes Schliessen neu öffnen, Stand ist noch Erledigt.
- [ ] Test `Loeschen_entfernt_alles`: Schritte, Istwerte und Entscheidungen der Anlage sind weg.
- [ ] Test `Ablehnung_braucht_Begruendung`: Leere Begründung ergibt `ArgumentException`.
- [ ] Test `Neuere_Datenbank_wird_nicht_geoeffnet`: Höhere Schemaversion ergibt `DatenbankZuNeu`, die Datei bleibt unverändert.
- [ ] Tests ausführen, sie schlagen fehl. Umsetzen. Tests grün. Commit «Datenbank».

## Aufgabe 7: Fotos

**Dateien:** `src/WrAssistent.Daten/FotoSpeicher.cs`, `tests/WrAssistent.Daten.Tests/FotoSpeicherTests.cs`

**Liefert:** `Foto Importiere(Guid anlageId, string schrittId, string quellpfad)`, `IReadOnlyList<Foto> Fotos(Guid anlageId)` und `void Loesche(Guid fotoId)`, void LoescheAlle(Guid anlageId). `record Foto(Guid Id, Guid AnlageId, string SchrittId, string Dateiname, string Sha256)`. Die Dateien liegen im Ordner `fotos` neben der Datenbank.

- [ ] Test `Foto_wird_kopiert`: Das Original bleibt, die Kopie hat dieselbe Prüfsumme.
- [ ] Test `Standort_wird_entfernt`: Eine JPEG-Datei mit GPS-Daten hat nach dem Import keine mehr. Die Prüfsumme gilt für die bereinigte Datei, der erste Test nutzt deshalb ein Bild ohne Metadaten.
- [ ] Test `Falsches_Format`: Eine Textdatei mit Endung `.jpg` ergibt `FotoFehler`. Erlaubt sind JPEG und PNG.
- [ ] Test `Loeschen_der_Anlage_loescht_Fotos`: LoescheAlle entfernt Dateien und Einträge. Die App ruft es vor AnlagenSpeicher.Loesche auf.
- [ ] Tests ausführen, sie schlagen fehl. Umsetzen. Tests grün. Commit «Fotos».

## Aufgabe 8: Verschlüsseltes Backup

**Dateien:** `src/WrAssistent.Daten/Sicherung.cs`, `src/WrAssistent.Daten/PasswortTresor.cs`, `tests/WrAssistent.Daten.Tests/SicherungTests.cs`

**Liefert:**

```csharp
record SicherungsErgebnis(bool Erfolg, string? Pfad, int Anlagen, string? Fehler);
class Sicherung {
    Sicherung(Datenbank db, string fotoOrdner, TimeProvider uhr);
    SicherungsErgebnis Erstelle(string zielordner, string passwort);
    bool IstFaellig(DateTimeOffset? letzteErfolgreiche);
}
interface IPasswortTresor { void Merke(string passwort); string? Lies(); }
```

**Format der Datei `wra-JJJJMMTT-HHMMSS.wrsicherung`:** Kennung `WRS1`, 16 Byte Salt, 12 Byte Nonce, danach mit AES-256-GCM verschlüsselt ein ZIP mit Datenbank, Fotos und `inhalt.json` (Schemaversion, Anzahl Anlagen, Prüfsummen). Der Schlüssel entsteht mit PBKDF2-SHA256 und 600 000 Runden. Kennung, Salt und Nonce sind als Zusatzdaten mitgeschützt.

**Ablauf:** Schnappschuss mit der Backup-Funktion von SQLite, verschlüsseln, unter temporärem Namen schreiben, zurücklesen und prüfen, erst dann umbenennen. Danach alte Dateien löschen, bis 30 bleiben. Damit das tägliche Backup ohne Nachfrage läuft, liegt das Passwort mit Windows DPAPI geschützt im Benutzerprofil.

- [ ] Test `Sicherung_ist_verschluesselt`: Der Anlagenname kommt in den Bytes der Datei nicht vor.
- [ ] Test `Sicherung_wird_geprueft`: Nach `Erstelle` sind `Erfolg` wahr und `Anlagen` 3, bei 3 Anlagen.
- [ ] Test `Zielordner_fehlt`: `Erfolg` ist falsch, `Fehler` nennt den Ordner, das Datum der letzten Sicherung bleibt gleich.
- [ ] Test `Es_bleiben_30`: Nach 31 Sicherungen gibt es 30, die älteste fehlt. Fremde Dateien im Ordner bleiben.
- [ ] Test `Fehler_loescht_nichts`: Scheitert die Prüfung, bleiben alle alten Sicherungen.
- [ ] Test `Faellig`: Letzte Sicherung gestern ergibt wahr, heute falsch, noch nie wahr. Es zählt das lokale Datum.
- [ ] Test `Leeres_Passwort` und Passwörter unter 10 Zeichen ergeben `ArgumentException`.
- [ ] Tests ausführen, sie schlagen fehl. Umsetzen. Tests grün. Commit «Verschlüsseltes Backup».

## Aufgabe 9: Wiederherstellen

**Dateien:** `src/WrAssistent.Daten/Wiederherstellung.cs`, `tests/WrAssistent.Daten.Tests/WiederherstellungTests.cs`

**Liefert:** `SicherungsInhalt Pruefe(string datei, string passwort)` und `void StelleWiederHer(string datei, string passwort, string datenordner)`. `record SicherungsInhalt(DateTimeOffset Zeit, int Anlagen, int SchemaVersion)`. Fehler sind `PasswortFalschOderBeschaedigt` und `SicherungZuNeu`.

**Ablauf:** In einen Nebenordner entpacken, prüfen, aktuellen Stand lokal nach `vor-wiederherstellung` sichern, dann tauschen. Scheitert der Tausch, kommt der alte Stand zurück.

- [ ] Test `Rundreise_in_leeren_Ordner`: Anlagen, Schritte, Entscheidungen und Fotos sind gleich. Das simuliert den zweiten Rechner.
- [ ] Test `Falsches_Passwort`: Fehler, die Prüfsummen der aktuellen Daten sind unverändert.
- [ ] Test `Ein_Byte_veraendert`: Gleiches Verhalten.
- [ ] Test `Abgeschnittene_Datei`: Gleiches Verhalten.
- [ ] Test `Alter_Stand_wird_gesichert`: `vor-wiederherstellung` enthält danach die vorherigen Daten.
- [ ] Test `Pfade_im_ZIP`: Ein Eintrag `../x` wird abgelehnt.
- [ ] Tests ausführen, sie schlagen fehl. Umsetzen. Tests grün. Commit «Wiederherstellen».

## Aufgabe 10: Protokoll und Prüfbericht als PDF

**Dateien:** `src/WrAssistent.Protokoll/ProtokollErsteller.cs`, `src/WrAssistent.Protokoll/Schrift/` (eingebettete Schrift mit Lizenzdatei), `tests/WrAssistent.Protokoll.Tests/ProtokollTests.cs`

**Liefert:**

```csharp
enum Berichtsart { Einrichtung, Pruefung }
record ProtokollDaten(Berichtsart Art, Anlage Anlage, Sollwertsatz Soll,
    IReadOnlyList<Istwert> Ist, IReadOnlyList<Entscheidung> Entscheidungen,
    IReadOnlyList<Foto> Fotos, DateTimeOffset Erstellt);
class ProtokollErsteller {
    void Schreibe(ProtokollDaten daten, Stream ziel);
    static string Dateiname(ProtokollDaten daten);
}
```

Reihenfolge im PDF: Kopf mit Anlage und Gerät, offene Punkte und Hinweise, Tabelle mit Soll, Ist, Quelle und Status, abgelehnte Vorschläge mit Begründung, Fotos, Regelversion und Seitenzahl.

- [ ] Test `Inhalt`: Der ausgelesene Text enthält «240 A», «Antwort 4», «Deye empfiehlt 0.5 C» und «Regelversion 1.0».
- [ ] Test `Offener_Wert`: Bei `lv-15` steht beim Ladestrom «offen, von Hand: 200 A», wenn 200 eingegeben ist.
- [ ] Test `Nicht_bestaetigte_Werte_sind_sichtbar`: Ohne Istwert steht «nicht bestätigt», nie ein Haken.
- [ ] Test `Umlaute_und_lange_Namen`: «Zürcher Gebäudegenossenschaft Äußere Straße» mit 120 Zeichen steht vollständig im PDF.
- [ ] Test `Dateiname`: Aus «Haus A/B: Süd» wird `Protokoll_Haus-A-B-Süd_2026-12-26.pdf`.
- [ ] Test `Keine_scharfen_S_in_eigenen_Texten`: Die festen Texte enthalten kein «ß».
- [ ] Tests ausführen, sie schlagen fehl. Umsetzen. Tests grün. Commit «PDF-Protokoll».

## Aufgabe 11: Oberfläche, Anlagen und Rechner

**Voraussetzung für die Aufgaben 11 bis 13:** Der neue Entwurf ist freigegeben, die Skill frontend-design ist geladen. Aussehen und Anordnung folgen dem Entwurf, Inhalt und Regeln diesem Plan.

**Dateien:** `src/WrAssistent.App/App.axaml`, `Ansichten/HauptAnsicht.axaml`, `Ansichten/AnlageAnsicht.axaml`, `AnsichtModelle/HauptModell.cs`, `AnsichtModelle/AnlageModell.cs`, `tests/WrAssistent.App.Tests/AnlageAnsichtTests.cs`

**Nutzt:** `IHerstellerModul`, `AnlagenSpeicher`. **Liefert:** `HauptModell` mit `Anlagen`, `Gewaehlt`, `NeueAnlage()` und `BestehendePruefen()`; `AnlageModell` mit `Eckdaten`, `Sollwerte` und `Hinweise`.

- [ ] Test `Rechner_zeigt_Formel_und_Quelle`: 12 kW mit 4 Modulen zeigt «240 A», «Antwort 4» und den Hinweis auf 200 A.
- [ ] Test `Offener_Wert_ist_eingebbar`: 15 kW mit 4 Modulen zeigt «offen» und ein Eingabefeld.
- [ ] Test `Anderes_Modell_warnt`: Warnung sichtbar, keine Sollwerte, die Einrichtung ist gesperrt.
- [ ] Test `CosPhi_ohne_Vorauswahl`: Das Feld ist leer, bis der Installateur die Vorgabe des Netzbetreibers wählt.
- [ ] Test `Kleiner_Bildschirm`: Bei 1024 × 640 sind alle Knöpfe erreichbar.
- [ ] Tests ausführen, sie schlagen fehl. Umsetzen. Tests grün. Bildschirmfotos mit dem Entwurf vergleichen. Commit «Anlagen und Rechner».

## Aufgabe 12: Geführte Einrichtung und Abschluss

**Dateien:** `Ansichten/EinrichtungAnsicht.axaml`, `Ansichten/AbschlussAnsicht.axaml`, `AnsichtModelle/EinrichtungModell.cs`, `AnsichtModelle/AbschlussModell.cs`, `tests/WrAssistent.App.Tests/EinrichtungTests.cs`

**Nutzt:** `Schritte`, `SetzeSchritt`, `SpeichereIstwert`, `FotoSpeicher`, `ProtokollErsteller`. **Liefert:** `EinrichtungModell` mit `Aktuell`, `Bestaetige()`, `Zurueck()` und `Spaeter()`.

- [ ] Test `Bestaetigen_speichert_sofort`: Nach `Bestaetige()` ist der Schritt in der Datenbank erledigt und jeder Wert als Istwert gespeichert.
- [ ] Test `Weiter_nach_Neustart`: Ein neues Modell startet beim ersten offenen Schritt.
- [ ] Test `Abweichender_Wert`: Der Installateur kann statt des Sollwerts einen anderen Wert mit Begründung eintragen. Gespeichert werden ein Istwert und eine Entscheidung «Abgelehnt» mit der Begründung.
- [ ] Test `Foto_bei_Sicherheit`: `netzcode` und `signalinsel` verlangen ein Foto. Ohne Foto geht es weiter, das Protokoll vermerkt «Foto fehlt».
- [ ] Test `Abschluss_zeigt_Offenes`: Schritte mit «Später» und fehlende Fotos stehen oben, das PDF bleibt möglich.
- [ ] Tests ausführen, sie schlagen fehl. Umsetzen. Tests grün. Commit «Geführte Einrichtung».

## Aufgabe 13: Prüfung und Sicherung in der Oberfläche

**Dateien:** `Ansichten/PruefungAnsicht.axaml`, `Ansichten/SicherungAnsicht.axaml`, `AnsichtModelle/PruefungModell.cs`, `AnsichtModelle/SicherungModell.cs`, `tests/WrAssistent.App.Tests/PruefungTests.cs`, `tests/WrAssistent.App.Tests/SicherungAnsichtTests.cs`

**Nutzt:** `Pruefe`, `Zahleneingabe`, `Sicherung`, `Wiederherstellung`, `IPasswortTresor`.

- [ ] Test `Eingabe_mit_Komma`: «43,6» wird angenommen, «abc» zeigt eine Meldung am Feld.
- [ ] Test `Ablehnen_braucht_Grund`: Ohne Begründung lässt sich der Vorschlag nicht ablehnen.
- [ ] Test `Nichts_uebersehen`: Nicht geprüfte Werte sind aufgelistet. «Alles in Ordnung» erscheint nur, wenn diese Liste leer ist.
- [ ] Test `Sicherung_ehrlich`: Nach einem Fehler steht «Sicherung fehlgeschlagen» mit Grund und «Erneut versuchen».
- [ ] Test `Taeglich_beim_Start`: Ist eine Sicherung fällig, läuft sie einmal im Hintergrund.
- [ ] Test `Erster_Start`: Ohne Passwort und Zielordner fordert die App dazu auf und zeigt «Noch nicht gesichert».
- [ ] Test `Wiederherstellen_fragt_nach`: Vor dem Tausch zeigt die App Datum und Anzahl Anlagen der Sicherung.
- [ ] Tests ausführen, sie schlagen fehl. Umsetzen. Tests grün. Commit «Prüfung und Sicherung».

## Aufgabe 14: Windows-Installer

**Dateien:** `installer/setup.iss`, `.github/workflows/installer.yml`, `docs/installation.md`

- [ ] App mit .NET-Laufzeit für `win-x64` veröffentlichen, damit nichts nachinstalliert werden muss.
- [ ] Inno Setup installiert pro Benutzer ohne Administratorrechte. Deinstallieren lässt Daten und Sicherungen stehen und sagt das.
- [ ] Der GitHub-Lauf baut `Wechselrichter-Assistent-Setup-1.0.0.exe`, installiert sie still auf `windows-latest`, startet die App mit `--selbsttest` und erwartet Exit-Code 0. Der Selbsttest lädt die Regeln, legt eine Datenbank an und schreibt ein PDF.
- [ ] Update über eine ältere Version: Die Anlagen sind danach noch da.
- [ ] Commit «Installer».

## Aufgabe 15: Abnahme

Diese Punkte prüft ein Mensch. Erst danach ist Etappe 1 fertig.

- [ ] Installation auf dem Lenovo mit Windows 11.
- [ ] Internet ausschalten, alle Funktionen durchgehen.
- [ ] **Backup auf dem Lenovo erstellen und auf einem zweiten Rechner wiederherstellen.** Anlagen, Fotos und Protokoll vergleichen.
- [ ] Englische Menünamen am Gerät mit der App vergleichen, zuerst am 15-kW-Gerät.
- [ ] Eine echte Anlage ohne die PDF-Anleitung einrichten und protokollieren.
- [ ] Eine bestehende Anlage prüfen und den Prüfbericht erstellen.
- [ ] Dein Ja zur Abnahme. Erst dann beginnt die Planung von Etappe 2.

## Abdeckung des Konzepts

| Konzept, Etappe 1 | Aufgabe |
| --- | --- |
| Anlagen und Eckdaten | 6, 11 |
| Rechner mit Formel | 3, 11 |
| 11 Einrichtungsschritte | 4, 12 |
| Prüfung mit abgetippten Werten | 5, 13 |
| Fotos | 7, 12 |
| PDF-Protokoll und Prüfbericht | 10, 12, 13 |
| Backup und Wiederherstellung | 8, 9, 13, 15 |
| Offline, ohne Gerätezugriff | 1, 15 |
| Windows-Installer | 14 |

Der Lesetest am 15-kW-Gerät gehört zur Vorbereitung von Etappe 2 und bekommt einen eigenen Plan.
