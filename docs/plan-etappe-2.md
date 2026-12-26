# Etappe 2: Umsetzungsplan Auslesen im LAN

26\. Dez. 2026

> **Für Agenten:** Pflicht-Skill superpowers:executing-plans oder superpowers:subagent-driven-development, Aufgabe für Aufgabe, mit superpowers:test-driven-development. Vor jedem «fertig» superpowers:verification-before-completion.

**Ziel:** Die App findet den Deye-Wechselrichter im eigenen Netz, erkennt Typ und Leistung selbst und liest die Einstellungen aus, ohne je zu schreiben.

**Aufbau:** `WrAssistent.Verbindung` enthält als einziges Projekt Netzwerkcode: Suche, Solarman V5 (Port 8899) und Modbus TCP (Port 502). `WrAssistent.DeyeLesen` ist netzfrei: Es übersetzt Register in Istwerte mit den Sollwert-Ids der Regeln. Die Ansichten «Gerät auslesen» und «Live» gehören zur App. Kern, Deye und Daten bleiben unverändert.

**Technik:** C# mit .NET 10, nur die Standardbibliothek, xUnit.

**Grundlage:** [Konzept](konzept.md), Abschnitte «Etappen» und «Zugang zum Gerät ab Etappe 2»

## Globale Vorgaben

- Etappe 2 schreibt nie auf ein Gerät. Im Code gibt es nur Funktionscode 3 (Holding-Register lesen).
- Register nur mit Quelle. Jedes Register ist «offen», bis der Wert am Display des gleichen Modells bestätigt ist. Stand 26.12.2026: Beim 15-kW-Modell sind die Einstellungen am Display verglichen und «bestätigt», ausser «Last zuerst» (Register 141, Rohwert noch nicht bekannt). Offen sind auch alle anderen Modelle, die Live-Werte mit ihren Vorzeichen und Auswahltexte, die an diesem Gerät nicht eingestellt waren.
- Unbekannter Gerätetyp oder unbekannte Leistung: warnen, keine Einstellungen deuten.
- Was nicht sicher gelesen werden kann, gilt als «von Hand prüfen», nie als «in Ordnung».
- Gesucht wird nur im eigenen privaten Netz, nie im Internet.
- Keine Seriennummern, Passwörter oder Kundendaten im Repository. Testberichte enthalten weder Seriennummern noch IP-Adressen.
- Oberfläche deutsch mit Schweizer Rechtschreibung, Gerätenamen englisch.

## Was die App selbst erkennt

| Angabe | Woher | Von Hand nötig |
| --- | --- | --- |
| IP-Adresse des Loggers | Rundruf auf UDP 48899, dazu Prüfung der Ports 8899 und 502 im eigenen Netz | Nur bei anderem Netz oder Gäste-WLAN |
| Seriennummer des Loggers | Antwort auf den Rundruf | Nur bei Port 8899 ohne Antwort; steht auf dem Logger |
| Niedervolt oder Hochvolt | Register 0 | Nein |
| Nennleistung | Register 20 und 21 | Nein |
| Seriennummer Wechselrichter | Register 3 bis 7 | Nein |
| Firmware | Register 13 bis 18, Rohwerte | Nein |
| Genaue Verkaufsbezeichnung, z. B. «SG05LP3-EU-SM2» | Kein Register bekannt | Ja, vom Typenschild |
| Netzcode, Q(U), Signalinsel-Modus, Netz-Signal, PF | Keine gesicherte Registerquelle | Ja, vom Display |

**Gesperrte Logger:** Beim SUN-15K-SG05LP3-EU-SM2 ist ein neuer Loggertyp dokumentiert (Firmware `DYDA_WiBLE`). Mit Version 1.6 war kein lokaler Zugriff möglich. Nach einem Update auf 1.7 durch den Deye-Support ging Port 502, wenn auf der Webseite des Loggers unter «Link2» Modbus TCP eingeschaltet wurde. Quellen: [Home-Assistant-Forum](https://community.home-assistant.io/t/home-assistant-deye-inverters-data-loggers/942625/18), [ha-solarman #1159](https://github.com/davidrapan/ha-solarman/discussions/1159). Diese Umstellung macht ein Mensch, nie die App.

## Heikle Fälle

1. Ein anderes Gerät mit Port 502 (Wärmepumpe, Zähler) wird nicht als Deye ausgegeben (Aufgabe 5).
2. Der Logger schickt zwischendurch ein Lebenszeichen oder eine alte Antwort. Es gilt nur die passende Antwort (Aufgabe 2).
3. Die Antwort kommt in Stücken oder bricht ab. Kein Hängenbleiben, kein halber Wert (Aufgaben 2 und 3).
4. Die sechs Nutzungszeiten sind verschieden eingestellt. Die App meldet das und nimmt nicht einfach den ersten Wert (Aufgabe 4).
5. Ein Teil der Register antwortet nicht. Der Rest wird gelesen, der fehlende Teil erscheint als «nicht gelesen» (Aufgabe 5).

## Aufgabe 1: Modbus-Rahmen, nur lesend

**Dateien:** `src/WrAssistent.Verbindung/ModbusRahmen.cs`, `src/WrAssistent.Verbindung/IRegisterLeser.cs`, `tests/WrAssistent.Verbindung.Tests/ModbusRahmenTests.cs`, `tests/WrAssistent.Kern.Tests/AbhaengigkeitTests.cs`

**Liefert:**

```csharp
interface IRegisterLeser : IAsyncDisposable {
    Task<ushort[]> LiesAsync(ushort start, ushort anzahl, CancellationToken ct);
}
class VerbindungsFehler : Exception;            // Netz oder Protokoll
class GeraeteFehler : VerbindungsFehler { byte Code; }  // Modbus-Fehlercode des Geräts
static class ModbusRahmen {
    const byte Lesen = 3;
    const ushort MaxRegister = 16;
    static ushort Pruefsumme(ReadOnlySpan<byte> daten);
    static byte[] RtuAnfrage(byte adresse, ushort start, ushort anzahl);
    static ushort[] LiesRtuAntwort(ReadOnlySpan<byte> rahmen, byte adresse, ushort anzahl);
    static byte[] TcpAnfrage(ushort vorgang, byte adresse, ushort start, ushort anzahl);
    static ushort[] LiesPdu(ReadOnlySpan<byte> pdu, ushort anzahl);
}
```

Höchstens 16 Register pro Anfrage, weil ein Deye-Gerät bei mehr nicht mehr antwortete ([deye-inverter-mqtt](https://github.com/kbialek/deye-inverter-mqtt)).

- [ ] Test `Bekannte_Anfrage`: Adresse 1, Start 0, Anzahl 10 ergibt `01 03 00 00 00 0A C5 CD`.
- [ ] Test `Antwort_lesen`, `Doppelte_Nullen_am_Ende` (Eigenheit von Deye), `Falsche_Pruefsumme`, `Falsche_Adresse`, `Zu_kurz`, `Geraetefehler_nennt_Code`.
- [ ] Test `Zu_viele_Register` und `Null_Register`: `ArgumentOutOfRangeException`.
- [ ] Test `Kein_Netzwerkcode`: nur `WrAssistent.Verbindung` ist ausgenommen. Test `Verbindung_kann_nur_lesen`: Keine Methode heisst «Schreib» oder «Write», `Lesen` ist der einzige Funktionscode.
- [ ] Rot, umsetzen, grün, Commit.

## Aufgabe 2: Solarman V5

**Dateien:** `src/WrAssistent.Verbindung/SolarmanRahmen.cs`, `src/WrAssistent.Verbindung/SolarmanLeser.cs`, Tests dazu mit einem echten TCP-Gegenstück auf 127.0.0.1

**Liefert:** `static Task<SolarmanLeser> SolarmanLeser.VerbindeAsync(IPAddress ip, int port, uint loggerSerie, byte adresse, TimeSpan frist, CancellationToken ct)`

**Rahmen** (Quelle: [pysolarmanv5](https://pysolarmanv5.readthedocs.io/en/stable/solarmanv5_protocol.html)): `A5`, Länge (2, LE), Steuercode `10 45`, Laufnummer (2, LE), Logger-Seriennummer (4, LE), `02`, 14 Nullbytes, Modbus-RTU, Summe modulo 256 über alles ausser Start, Summe und Ende, `15`. Antwort: Steuercode `10 15`, Modbus ab Byte 25.

- [ ] Test `Anfrage_Byte_fuer_Byte`, `Antwort_lesen`, `Falsche_Summe`, `Falsche_Seriennummer`.
- [ ] Test `Lebenszeichen_wird_uebersprungen`, `Alte_Antwort_wird_uebersprungen`, `Antwort_in_Stuecken`, `Keine_Antwort_endet_nach_Frist`, `Verbindung_bricht_ab`.
- [ ] Rot, umsetzen, grün, Commit.

## Aufgabe 3: Modbus TCP

**Dateien:** `src/WrAssistent.Verbindung/ModbusTcpLeser.cs`, Tests dazu

**Liefert:** `static Task<ModbusTcpLeser> ModbusTcpLeser.VerbindeAsync(IPAddress ip, int port, byte adresse, TimeSpan frist, CancellationToken ct)`

- [ ] Test `Lesen`, `Falscher_Vorgang_wird_uebersprungen`, `Antwort_in_Stuecken`, `Geraetefehler`, `Keine_Antwort_endet_nach_Frist`.
- [ ] Rot, umsetzen, grün, Commit.

## Aufgabe 4: Registerkarte und Deutung

**Dateien:** `src/WrAssistent.DeyeLesen/register/deye-register.json`, `Registerkarte.cs`, `Geraeteerkennung.cs`, `Istwertleser.cs`, `tests/WrAssistent.DeyeLesen.Tests/`

**Liefert:**

```csharp
record Geraet(Batterieart? Art, decimal? LeistungKw, string? ModellId, string Seriennummer, string Firmware);
enum Lesestand { Gelesen, Uneinheitlich, NichtDeutbar, NichtGelesen }
record Lesewert(string SollwertId, string? Wert, string? Einheit, Lesestand Stand, string Hinweis,
    RegelStatus Status, string Roh, Quelle Quelle);
static class Geraeteerkennung { static Geraet Erkenne(IReadOnlyDictionary<ushort, ushort> register, IReadOnlyList<Modell> modelle); }
class Istwertleser {
    IReadOnlyList<Lesewert> Deute(Geraet geraet, IReadOnlyDictionary<ushort, ushort> register);
    IReadOnlyList<string> VonHand { get; }
    static IReadOnlyDictionary<string, string> FuerPruefung(IEnumerable<Lesewert> werte);
}
```

| Sollwert-Id | Register | Deutung |
| --- | --- | --- |
| batterie.typ | 98 | 1 = Lithium |
| batterie.kapazitaet | 102 | Ah |
| batterie.ladestrom, batterie.entladestrom | 108, 109 | A |
| batterie.schwach | 117 | % |
| netzladung.strom.betrieb | 128 | A |
| netzladung.aktiv | 130 | 0 aus, 1 ein |
| lastzuerst | 141, Bits 0 und 1 | 0 aus, 1 ein, sonst nicht deutbar |
| arbeitsmodus | 142 | 0 Selling First, 1 Zero Export To Load, 2 Zero Export To CT |
| solarverkauf | 145 | 0 aus, 1 ein |
| wochentage | 146 | Bits 1 bis 7 und Bit 0 gesetzt = alle ein |
| nutzungszeiten.soc | 166 bis 171 | %, nur wenn alle sechs gleich sind |
| nutzungszeiten.netz | 172 bis 177, Bit 0 | alle gesetzt = alle ein |
| solar.max | 340 | W, bei Hochvolt mal 10 |
| modbus.adresse | 1 | zweistellig |

Quellen je Register: Registerdefinition `deye_p3` von [ha-solarman](https://github.com/davidrapan/ha-solarman), gegengeprüft mit [deye-controller](https://github.com/githubDante/deye-controller) und [deye-inverter-mqtt](https://github.com/kbialek/deye-inverter-mqtt). Alles «offen» bis zum Test am Gerät.

- [ ] Test `Erkennt_Modell`: Typ 0x0005 und 0x0500 sind Niedervolt; 6, 7, 8, 0x0600, 0x0601 Hochvolt. 15 000.0 W ergibt `lv-15`. 10 kW ergibt kein Modell. Typ 3 ergibt keine Art.
- [ ] Test `Deutet_alle_Werte` mit einem vollständigen Registersatz und den Werten der Regeln.
- [ ] Test `Verschiedene_Nutzungszeiten`, `Fehlendes_Register`, `Unbekannter_Rohwert`, `Unbekanntes_Modell_deutet_nichts`, `Solar_max_Hochvolt`.
- [ ] Test `Jeder_Sollwert_ist_abgedeckt`: Jede Id der Deye-Regeln ist in der Karte oder in `VonHand`, `netzcode` und `signalinsel` immer in `VonHand`.
- [ ] Test `Fuer_Pruefung_nur_Gelesenes`: Uneinheitliche und fehlende Werte fehlen im Wörterbuch.
- [ ] Rot, umsetzen, grün, Commit.

## Aufgabe 5: Suche im Netz

**Dateien:** `src/WrAssistent.Verbindung/LoggerSuche.cs`, `src/WrAssistent.Verbindung/Netze.cs`, `src/WrAssistent.DeyeLesen/Ausleser.cs`, Tests dazu

**Liefert:**

```csharp
record Fund(IPAddress Ip, uint? LoggerSerie, bool Port8899, bool Port502);
static class Netze { static IReadOnlyList<Netz> Eigene(); static IEnumerable<IPAddress> Adressen(IPAddress ip, int praefix); static IPAddress Rundruf(IPAddress ip, int praefix); }
class LoggerSuche { Task<IReadOnlyList<Fund>> SucheAsync(CancellationToken ct); Task<Fund> PruefeAsync(IPAddress ip, CancellationToken ct); static bool LiesAntwort(string text, out IPAddress ip, out uint? serie); }
class Ausleser { static Task<Auslesung> LiesAsync(IRegisterLeser leser, IReadOnlyList<Modell> modelle, CancellationToken ct); }
record Auslesung(Geraet Geraet, IReadOnlyDictionary<ushort, ushort> Register, IReadOnlyList<Lesewert> Werte, IReadOnlyList<string> Fehler);
```

Rundruf `WIFIKIT-214028-READ` an UDP 48899, Antwort `IP,MAC,Seriennummer`. Danach die Ports 8899 und 502 auf höchstens 254 Adressen pro Netz, grössere Netze werden auf das /24 des Laptops begrenzt.

- [ ] Test `Antwort_lesen`, `Kaputte_Antwort`, `Rundruf_Adresse` (192.168.1.20/24 und 10.0.5.7/23), `Grosses_Netz_wird_begrenzt`, `Oeffentliche_Adresse_wird_nicht_durchsucht`.
- [ ] Test `Rundruf_findet_Logger` und `Portsuche_findet_Geraet_ohne_Rundruf` mit echten Sockets auf 127.0.0.1.
- [ ] Test `Fremdes_Geraet`: Unbekannter Typ, keine Istwerte, nach der Erkennung wird nichts weiter gelesen.
- [ ] Test `Teilausfall`: Ein Block scheitert, die anderen Werte sind da.
- [ ] Rot, umsetzen, grün, Commit.

## Aufgabe 6: Verbindung zum Gerät und Testbericht

**Dateien:** `src/WrAssistent.DeyeLesen/Sitzung.cs`, `Testbericht.cs`, Tests dazu

**Liefert:** `Sitzung.Pruefe(Fund, Verbindungsangaben)` mit `Bereit`, `SeriennummerFehlt` oder `Gesperrt`, `Sitzung.OeffneAsync(...)`, `LiesAsync`, `LiveAsync` und `Testbericht.Schreibe(...)`.

Sind beide Ports offen, versucht die Sitzung zuerst Modbus TCP und weicht sonst auf Solarman aus. Der Testbericht stellt gelesene Werte und Platz für den Displaywert nebeneinander und enthält die Rohwerte. Seriennummern und IP-Adressen fehlen darin.

- [ ] Test `Weicht_auf_Solarman_aus`, `Falsche_Seriennummer`, `Fremdes_Geraet_bleibt_unbekannt`, `Gesperrter_Logger`.
- [ ] Test `Keine_Seriennummer_auch_nicht_als_Rohwert`, `Nennt_Werte_Rohwerte_und_Handarbeit`.
- [ ] Rot, umsetzen, grün, Commit.

## Aufgabe 7: Live-Werte

**Dateien:** `src/WrAssistent.DeyeLesen/Live.cs`, Tests dazu

**Liefert:** `Livewerte` mit Zustand, Solarleistung, Batterieladung und Batterieleistung, Netz, Hausverbrauch, Abgabe und Auslastung in Prozent der Nennleistung. Nur aktuelle Werte, kein Verlauf. Fehlende oder unglaubwürdige Werte sind leer, nie 0.

- [ ] Tests für Niedervolt, Hochvolt (Solar und Batterie in 10 W), Leistungen über 32 767 W, fehlende Register.
- [ ] Rot, umsetzen, grün, Commit.

## Nachtrag: Angaben von Hand

Wunsch vom 26. Dez. 2026: Klappt die Verbindung nicht, kann man die Angaben in der App nachträglich eingeben.

**Dateien:** `src/WrAssistent.DeyeLesen/Verbindungsangaben.cs`, `src/WrAssistent.DeyeLesen/Verbindungshilfe.cs`, dazu Tests

- Eingebbar: IP-Adresse, Seriennummer und Firmware des Loggers, Modbus-Adresse, Verbindungsart und Modell. Alles ist freiwillig, von Hand geht vor gefunden
- Das Modell von Hand ergänzt nur, was das Gerät nicht meldet. Meldet es etwas anderes, bleibt es unbekannt und es gibt keine Sollwerte
- `Verbindungshilfe.Rate(...)` nennt die Ursache, die nächsten Schritte und das Feld, das man dafür ausfüllt
- Die Firmware wird nur für Hinweise und den Testbericht gebraucht, sie ändert nichts am Auslesen

## Aufgabe 8: Ansichten «Gerät auslesen» und «Live»

**Dateien:** `Geraetezugang.cs`, `AuslesenModell.cs`, `LiveModell.cs` und die Ansichten dazu in `src/WrAssistent.App`. Angemeldet in `Registrierung.cs`.

- «Gerät auslesen»: suchen, Gerät wählen, Werte zeigen, in die Prüfung übernehmen, Testbericht speichern
- Formular für die Angaben von Hand. Hinweise aus `Verbindungshilfe`, ein Klick springt zum passenden Feld
- Angaben pro Anlage speichern, damit man sie nur einmal eingibt
- Jeder ausgelesene Wert steht als «ausgelesen, noch nicht am Display bestätigt», solange sein Register «offen» ist. Beim Übernehmen in die Prüfung bestätigt der Installateur, dass er verglichen hat
- Bei Zeitüberschreitung auch die Modbus-Adresse als Ursache nennen und änderbar machen
- Istwerte mit Herkunft «ausgelesen» speichern, damit sie im Backup liegen
- «Live»: aktualisiert sich, solange die Ansicht offen ist, und trennt die Verbindung beim Verlassen

## Abnahme

Etappe 2 ist erst fertig, wenn die ausgelesenen Werte bei jedem unterstützten Modell mit dem Display übereinstimmen. Zuerst mit 15 kW Niedervolt. Erst danach wechseln dessen Register auf «bestätigt».
