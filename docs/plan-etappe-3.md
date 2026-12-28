# Etappe 3: Umsetzungsplan Werte schreiben

26\. Dez. 2026

**Status: Von Guy freigegeben am 26.12.2026, mit Strömen. Der Bau wartet auf die übrigen Voraussetzungen.**

> **Für Agenten:** Pflicht-Skill superpowers:subagent-driven-development oder superpowers:executing-plans, Aufgabe für Aufgabe, mit superpowers:test-driven-development. Vor jedem «fertig» superpowers:verification-before-completion.

**Ziel:** Die App schreibt einzeln freigegebene Werte auf einen getesteten Deye-Wechselrichter, liest sie zurück und protokolliert jede Änderung.

**Aufbau:** `WrAssistent.Verbindung` bekommt einen Schreibbefehl, der nur Register aus einer festen Liste annimmt. Das neue, netzfreie Projekt `WrAssistent.DeyeSchreiben` entscheidet, was schreibbar ist, und führt den Ablauf. Die Datenbank hält den Stand vor jeder Änderung fest, bevor etwas gesendet wird.

**Technik:** C# mit .NET 10, Avalonia, SQLite, xUnit, ohne neue Pakete.

**Grundlage:** [Konzept](konzept.md), Abschnitte «Etappen» und «Sicherheitsregeln», dazu der [Plan zu Etappe 2](plan-etappe-2.md)

## Was mit der Freigabe entschieden ist

1. **Nur 15 kW Niedervolt.** Andere Modelle kommen einzeln dazu, sobald an einem solchen Gerät getestet wurde. Hochvolt braucht vorher einen eigenen Nachtrag.
2. **Elf Einstellungen**, siehe Tabelle «Schreibbar nach dem Test». Alles andere stellt der Installateur weiterhin am Display ein.
3. **Der Schreibtest ist die einzige Ausnahme** von «nur getestete Modelle»: Mit einer eigenen Testversion wird am 15-kW-Gerät zum ersten Mal geschrieben. Der Installateur steht dabei am Display.
4. **Von Hand eingegebener Ladestrom darf geschrieben werden.** Für 15 kW ist die Formel offen, die App hat also keinen eigenen Sollwert. Sie schreibt den eingegebenen Wert nur bis zur Stromgrenze von Batterie und Gerät (nächster Abschnitt) und protokolliert ihn als «offen, vom Installateur». Ohne belegte Batteriegrenze schreibt sie keinen Strom.
5. **Sicherung:** Der alte Stand liegt vor jeder Änderung in der Datenbank, sonst wird nicht geschrieben. Zusätzlich startet die App ein verschlüsseltes Backup. Scheitert nur dieses, warnt sie und fragt nach.

## Voraussetzungen

Der Bau beginnt erst, wenn alle vier erfüllt sind:

- [ ] Etappe 1 ist von Guy abgenommen.
- [ ] Etappe 2 ist von Guy abgenommen. Die Werte stimmen laut Guy mit dem Display überein (26.12.2026).
- [ ] Der Testbericht des 15-kW-Geräts mit Rohwerten liegt vor. Er belegt Modell, Protokollversion und die Register einzeln.
- [x] Dieser Plan ist freigegeben (26.12.2026).

## Globale Vorgaben

- Netzcode, Netzschutz und Signalinsel-Modus nur prüfen, nie schreiben. Das gilt auch für den Schreibtest.
- Nur getestete Modelle, vorher sichern, einzeln freigeben, zurücklesen, protokollieren.
- Kein Knopf «alles schreiben» und kein Schreiben ohne Klick, auch nicht zeitgesteuert.
- Kein Register und kein Sollwert ohne Quelle. Unbekanntes Modell: warnen, nichts schreiben.
- Ein Schreibbefehl wird nie automatisch wiederholt.
- «Geschrieben» heisst: zurückgelesen und gleich. Die Bestätigung des Geräts allein genügt nicht.
- Keine Seriennummern, IP-Adressen, Passwörter oder Kundendaten im Repository.
- Oberfläche deutsch mit Schweizer Rechtschreibung, Gerätenamen englisch, Aussehen nach Entwurf 3.

## Register und Quellen

**Quellen**

- **P:** [Deye-Protokoll V100 vom 16.09.2020](https://www.i4wifi.cz/uploads/faq/2003_2_modbus.deye.pdf), veröffentlicht vom Händler i4wifi. Register 60 bis 499 sind les- und schreibbar, geschrieben wird mit Funktionscode 0x10. Am 26.12.2026 wurden alle verwendeten Zeilen Seite für Seite im PDF nachgelesen: Nummern, Einheiten, Bits und Funktionscode stimmen mit der Schreibkarte überein. Einige chinesische Zeichen sind in der Datei beschädigt, der englische Text und die Zahlen sind lesbar. Das PDF ist eine bearbeitete Fassung des Händlers und gilt allgemein für dreiphasige Speichergeräte, die 15 kW nennt es nicht.
- **S:** [ha-solarman, deye_p3](https://github.com/davidrapan/ha-solarman/blob/main/custom_components/solarman/inverter_definitions/deye_p3.yaml), dort als einstellbar geführt.
- **C:** [deye-controller 0.2.4](https://pypi.org/project/deye-controller), dort als schreibbar geführt, laut Projekt getestet mit SUN-12K-SG04LP3.

**Schreibbar nach dem Test, nur 15 kW Niedervolt**

| Sollwert-Id | Register | Geschriebene Bits | Erlaubter Bereich | Quellen |
| --- | --- | --- | --- | --- |
| batterie.kapazitaet | 102 | alle | 1 bis 2000 Ah | P, S, C |
| batterie.ladestrom | 108 | alle | 0 A bis Stromgrenze | P, S, C |
| batterie.entladestrom | 109 | alle | 0 A bis Stromgrenze | P, S, C |
| batterie.schwach | 117 | alle | 0 bis 100 %, mindestens 2 unter 166 bis 171 | P, S, C |
| netzladung.strom.betrieb | 128 | alle | 0 A bis Stromgrenze | P, S, C |
| netzladung.aktiv | 130 | alle | 0 oder 1 | P, S, C |
| solarverkauf | 145 | alle | 0 oder 1 | P, S, C |
| wochentage | 146 | 0 bis 7 | 255 | P, S, C |
| nutzungszeiten.soc | 166 bis 171 | 0 bis 7 | 0 bis 100 %, mindestens 2 über 117 | P, S, C |
| nutzungszeiten.netz | 172 bis 177 | nur 0 | 1 | P, S, C |
| solar.max | 340 | alle | 1 bis 32 000 W | P (ohne Bereich), S und Gerätebericht |

- P nennt bei den Strömen höchstens 185 A, das Handbuch der 15-kW-Geräte 280 A. Als Gerätegrenze gilt das Handbuch. Erlaubt die Batterie im Schreibtest keinen Wert über 185 A, bleibt 185 A die Obergrenze.
- Bei 130 nennt P keine Werte, 0 und 1 stammen aus S und C.
- Bei 340 nennt P «Max Solar Sell Power», 1 W, les- und schreibbar, aber keinen Bereich. An einem SUN-8K-SG05LP3-EU-SM2 wurde das Register mit 0x10 geschrieben und richtig zurückgelesen ([Bericht](https://github.com/Developer089/deye-modbus-ha/issues/7)).
- Bei 146 schaltet Bit 0 zugleich «Time of use» ein. Die Rückfrage sagt das.
- 0x10 statt 0x06: Beim SUN-8K und SUN-12K der Reihe SG05LP3 blieb 0x06 ohne Wirkung ([Bericht SUN-8K](https://github.com/Developer089/deye-modbus-ha/issues/7), [Bericht SUN-12K](https://github.com/Developer089/deye-modbus-ha/pull/3)).

**Stromgrenze**

Es gilt der kleinere Wert: `GeraeteMaxA` des Wechselrichters (15 kW: 280 A) oder empfohlener Strom je Modul mal Modulzahl. Laden begrenzt 108 und 128, Entladen begrenzt 109.

| Typenschild der Batterie | Laden je Modul | Entladen je Modul | Quelle |
| --- | --- | --- | --- |
| SE-G5.1 Pro-B | 50 A | 50 A | [Datenblatt](https://download.axilogi.com/DEYE/Datasheet/SE-G5_1Pro-B.pdf), empfohlen; Maximum 100 A |
| SE-F16-A | 95 A | 157 A | [Deye](https://deye.com/product/se-f16-a/), empfohlen; Maximum dauernd 160 A und 230 A |

- Beispiel 15 kW mit SE-G5.1 Pro-B: 2 Module 100 A, 4 Module 200 A, ab 6 Modulen 280 A. Die 100 A bei 2 Modulen decken sich mit der Anleitung für 12 kW.
- Gerechnet wird mit dem empfohlenen Strom, nicht mit dem Maximum. Kein Datenblatt sagt, wie sich der Strom auf mehrere Module verteilt, darum bleibt Reserve. Das Multiplizieren mit der Modulzahl ist eine Annahme, Stand «offen», bis der Installateur sie bestätigt.
- Steht der Typ nicht genau so in der Tabelle, fehlt er oder passt er nicht zur gewählten Batterie, sind 108, 109 und 128 gesperrt. Weitere Typen brauchen ein Datenblatt.
- Die Kapazität im Gerät (102) muss Modulzahl mal Ah entsprechen. Sonst sind die Ströme gesperrt, bis Modulzahl oder Kapazität berichtigt ist.
- Die Grenze gilt auch beim Zurückschreiben und für Sollwerte aus den Regeln. Die 240 A bei 4 Modulen am 12-kW-Gerät liegen darüber und brauchen bei dessen Freigabe einen eigenen Entscheid.

**Offen, wird nicht geschrieben**

| Was | Grund |
| --- | --- |
| lastzuerst, Register 141 | Quellen widersprechen sich: P nennt 3 für Load First, S nennt 1. Der Rohwert im Testbericht zeigt, welche Schreibweise das Gerät verwendet |
| arbeitsmodus, Register 142 | Bestimmt, ob und wie eingespeist wird. Was beim Umschalten im laufenden Betrieb geschieht, ist nicht belegt |
| batterie.typ, Register 98 | Hängt mit Register 111 zusammen, Umschalten löste an einem Gerät die Meldung F13 aus ([Bericht](https://github.com/Developer089/deye-modbus-ha/issues/7)) |
| Alle Register bei Hochvolt | Beim SUN-50K-SG01HP3 enthalten 166 bis 171 zwei Werte je Register, und ein bestätigter Befehl auf 132 blieb ohne Wirkung ([Bericht](https://github.com/davidrapan/ha-solarman/issues/1202)) |
| 12 kW Niedervolt | Kein Gerät für den Test |
| netzsignal, batterie.aktivieren, mikro-inverter | Kein gesichertes Register |

**Nie schreibbar**

- netzcode, netz.phase, netz.spannung, pf, qu.aktiv, qu.q1, qu.q4, signalinsel
- modbus.adresse: Danach wäre das Gerät unter der alten Adresse weg und das Zurücklesen unmöglich
- Alle Register ausserhalb der ersten Tabelle, auch Ein/Aus (80), Sonderfunktionen (178, 179) und Netzwerte (180 bis 193)

## Ablauf einer Änderung

1. Gerät auslesen. Modell, Protokollversion und Seriennummer müssen zur Anlage passen.
2. Die App zeigt je Einstellung «jetzt» und «neu». Der Installateur gibt genau eine frei.
3. Die App prüft das Gerät nochmals und liest das Ziel frisch. Hat es sich seit der Anzeige geändert, bricht sie ab.
4. Sie speichert den Gerätestand und die Änderung als «begonnen».
5. Sie sendet einen einzigen Befehl.
6. Sie liest zurück, höchstens dreimal im Abstand von einer Sekunde, und speichert das Ergebnis.
7. Der Installateur kann den alten Wert zurückschreiben. Das ist eine neue Änderung mit denselben Schritten.

| Ergebnis | Bedeutung | Was die App sagt |
| --- | --- | --- |
| Bestaetigt | Zurückgelesen und gleich | «Geschrieben und zurückgelesen» |
| NichtUebernommen | Zurückgelesen, aber anders | Gelesener Wert, bitte am Display prüfen |
| Abgelehnt | Gerät meldet einen Modbus-Fehler, Wert unverändert | Fehlercode, nichts geändert |
| Ungewiss | Gesendet, aber nicht zurücklesbar | «Ergebnis unbekannt, bitte neu auslesen oder am Display prüfen» |

## Heikle Fälle

1. Die Verbindung bricht nach dem Senden ab. Die App sendet nicht nochmals und behauptet weder Erfolg noch Misserfolg (Aufgaben 2 und 5).
2. Der Laptop stürzt während des Schreibens ab. Beim nächsten Öffnen steht die Änderung als «Ergebnis unbekannt» da (Aufgabe 4).
3. Jemand ändert gleichzeitig am Display oder in der Cloud. Die App überschreibt das nicht (Aufgabe 5).
4. «Batterie schwach» und Nutzungszeiten werden beide geändert. Der Abstand von 2 % stimmt auch dazwischen (Aufgabe 3).
5. Im gleichen Register stehen fremde Bits, etwa «Generator» oder «Sell». Sie bleiben, wie sie sind (Aufgabe 3).

## Dateien

| Datei | Aufgabe |
| --- | --- |
| `src/WrAssistent.DeyeSchreiben/Schreibrahmen.cs` | Baut und prüft Befehl 0x10 |
| `src/WrAssistent.DeyeSchreiben/Registerschreiber.cs` | Sendet, nur für erlaubte Register |
| `src/WrAssistent.DeyeSchreiben/register/deye-schreiben.json` | Schreibkarte und Modellfreigaben mit Quelle |
| `src/WrAssistent.DeyeSchreiben/Schreibkarte.cs` | Liest und prüft die JSON-Datei |
| `src/WrAssistent.DeyeSchreiben/Schreibschranke.cs` | Feste Registerliste im Code, unabhängig vom JSON |
| `src/WrAssistent.DeyeSchreiben/Schreibplan.cs` | Entscheidet, was schreibbar ist |
| `src/WrAssistent.DeyeSchreiben/Schreibablauf.cs` | Führt eine Änderung aus |
| `src/WrAssistent.Daten/Migrationen/006_aenderungen.sql`, `Aenderungsbuch.cs` | Gerätestand und Änderungen |
| `src/WrAssistent.App/Schreiben/` mit `SchreibenModell.cs` und `SchreibenAnsicht.axaml` | Reiter «Werte schreiben» |

Die Migrationen 001 bis 004 bleiben unverändert. 005 ist für die Kundenverwaltung reserviert. Ist diese beim Baubeginn noch nicht drin, wird die Nummer mit ihr abgestimmt, denn die Nummern müssen lückenlos sein.

## Beim Bau entschieden

- Guy hat den Bau am 26.12.2026 mit «baue» ausgelöst. Das ist nicht die Abnahme von Etappe 1 und 2.
- Aller Schreibcode liegt in `WrAssistent.DeyeSchreiben`, auch Rahmen und Schreiber. `WrAssistent.Verbindung` kann weiterhin nur lesen.
- Die Testversion entsteht mit `-p:Schreibtest=true`. Die normale App enthält weder den Ordner `Schreiben` noch `WrAssistent.DeyeSchreiben.dll`, ein Test und `installer/baue.ps1` prüfen das. Die Testversion heisst «Wechselrichter-Assistent Schreibtest» und hat eigene Daten, eine eigene Kennung im Setup und einen eigenen GitHub-Lauf (Branch `bau/schreibtest`).
- Solange das Modell «im Test» steht, ist die Protokollversion der Freigabe leer, weil der Testbericht fehlt. «Frei» verlangt sie.
- Eine Änderung speichert neben den Rohwerten auch die lesbaren Werte, damit Protokoll und normale App sie ohne Schreibkarte zeigen.
- Jede Änderung verbindet neu. Das Backup läuft einmal je geöffnetem Reiter, der Gerätestand wird vor jeder Änderung gespeichert.
- Lässt sich das Ergebnis nicht speichern, erfährt der Installateur trotzdem, was am Gerät geschah.
- Nur die Modbus-Fehler 1 bis 3 gelten als Ablehnung. Bei allen anderen liest die App dreimal zurück, meldet nie «nichts geändert» und verlangt neues Auslesen.
- In der ganzen App läuft höchstens eine Änderung. Wer die Seite verlässt und zurückkommt, sieht, dass sie noch läuft. Wer vor dem Senden geht, bricht sie ab und liest das.
- Der GitHub-Lauf legt das Setup der Testversion nur ab, wenn das Repository privat ist.
- Die Testversion geht als ZIP an Guy, gebaut mit `dotnet publish -r win-x64 --self-contained -p:Schreibtest=true`. Der GitHub-Lauf testet nur.
- Ihre Backups heissen `wra-schreibtest-…`. Keine Version zeigt oder löscht die Backups der anderen.
- Liefert das Gerät nicht alle Werte, steht das im Reiter und in der Rückfrage. Mit Lücken schreibt die App nicht.
- Unmittelbar vor dem Befehl liest die App auf derselben Verbindung nochmals, wer antwortet, das Ziel und wovon es abhängt (117 zu 166 bis 171, 102 bei Strömen). Hat sich etwas geändert oder ist die Verbindung weg, sendet sie nichts. Ein kleiner Moment bleibt: Während des Schreibens bedient niemand Display oder Cloud.
- Steht im Register etwas, das die App nicht deuten kann, überschreibt sie es nicht.
- Zurückschreiben geht nur am selben Gerät, geprüft mit der Seriennummer des gespeicherten Stands.
- Rückfrage, Ergebnis und Verlauf zeigen die Rohwerte. Während einer Änderung löscht oder ersetzt die App keine Anlagen.
- Offen: Register 115 und 116 (Shutdown, Restart) liest die App nicht. Ob «Low Batt» darunter liegen darf, ist nicht belegt.
- Register 340 heisst im Deye-Protokoll V100 «Max Solar Sell Power», in den Regeln «Max Solar Power». Der gelesene Wert stimmte am 26.12.2026 mit dem Display überein. Im Schreibtest am Display prüfen, dass sich genau dieses Feld ändert und nicht «Max Sell Power» (143).

## Aufgabe 1: Schreibbefehl als Rahmen

**Dateien:** neu `Schreibrahmen.cs`, ändern `ModbusRahmen.cs`, Test `tests/WrAssistent.Verbindung.Tests/SchreibrahmenTests.cs`

**Liefert:**

```csharp
internal static class Schreibrahmen {
    const byte Befehl = 0x10;
    static byte[] Pdu(ushort start, IReadOnlyList<ushort> werte);           // 1 bis 6 Werte
    static void PruefeAntwort(ReadOnlySpan<byte> pdu, ushort start, ushort anzahl);
}
// ModbusRahmen, damit beide Befehle denselben Umschlag nutzen:
internal static byte[] Rtu(byte adresse, ReadOnlySpan<byte> pdu);
internal static byte[] Tcp(ushort vorgang, byte adresse, ReadOnlySpan<byte> pdu);
```

- [ ] Test `Befehl_Byte_fuer_Byte`: Start 340, Wert 8700 ergibt die PDU `10 01 54 00 01 02 21 FC`. Sechs Werte ab 166 ergeben Bytezahl `0C`.
- [ ] Test `Kein_Wert` und `Sieben_Werte`: `ArgumentOutOfRangeException`.
- [ ] Test `Antwort_passt` mit `10 01 54 00 01`, `Antwort_nennt_anderes_Register` und `Antwort_nennt_andere_Anzahl`: `VerbindungsFehler`. `90 02` ergibt `GeraeteFehler` mit Code 2.
- [ ] Rot, umsetzen, grün. Die bestehenden Tests zum Lesen laufen unverändert weiter. Commit.

## Aufgabe 2: Senden, nur für erlaubte Register

**Dateien:** neu `Registerschreiber.cs`, ändern `TcpLeser.cs`, `ModbusTcpLeser.cs`, `SolarmanLeser.cs`, `tests/Gemeinsam/DeyeAttrappe.cs`, Test `RegisterschreiberTests.cs`, `LeserTests.cs`

**Liefert:**

```csharp
public sealed class Registerschreiber(TcpLeser verbindung, IReadOnlySet<ushort> erlaubt) {
    Task SchreibeAsync(ushort start, IReadOnlyList<ushort> werte, CancellationToken ct);
}
public sealed class SchreibenUngewiss : VerbindungsFehler;   // gesendet, aber keine gültige Antwort
```

`ct` wirkt nur bis zum Senden. Danach gilt allein die Frist der Verbindung. `IRegisterLeser` bleibt unverändert und kann nur lesen. Die Attrappe beantwortet 0x10 und ignoriert auf Wunsch einzelne Register, bestätigt sie aber.

- [ ] Test `Schreibt_ueber_beide_Wege`: Port 502 und Solarman, danach steht der Wert in der Attrappe.
- [ ] Test `Nicht_erlaubtes_Register`: Start 176 mit sechs Werten scheitert ganz, weil 178 nicht erlaubt ist. Die Attrappe hat keine Anfrage erhalten.
- [ ] Test `Keine_Antwort`, `Verbindung_bricht_nach_dem_Senden_ab`, `Kaputte_Antwort`: `SchreibenUngewiss`, die Attrappe hat genau einen Befehl erhalten.
- [ ] Test `Verbindung_scheitert_vor_dem_Senden`: `VerbindungsFehler`, aber nicht `SchreibenUngewiss`.
- [ ] Test `Abbruch_nach_dem_Senden`: Die Antwort wird trotzdem abgewartet.
- [ ] `Verbindung_kann_nur_lesen` ersetzen durch `Nur_der_Registerschreiber_schreibt`: Ausser in `Registerschreiber` und `Schreibrahmen` heisst keine öffentliche Methode «Schreib» oder «Write», und `IRegisterLeser` hat nur `LiesAsync`.
- [ ] Rot, umsetzen, grün, Commit.

## Aufgabe 3: Schreibkarte, Schranke und Plan

**Dateien:** neues Projekt `src/WrAssistent.DeyeSchreiben` mit Verweis auf Kern, Verbindung und DeyeLesen, Test `tests/WrAssistent.DeyeSchreiben.Tests/`, ändern `WrAssistent.sln` und `AbhaengigkeitTests.cs` (Projekt eintragen)

**Liefert:**

```csharp
enum Freigabestand { ImTest, Frei }
record Schreibeintrag(string Id, ushort Start, ushort Anzahl, ushort Maske, int Min, int? Max, IReadOnlyList<Quelle> Quellen);
record Modellfreigabe(string ModellId, string Protokoll, Freigabestand Stand, IReadOnlyList<string> SollwertIds, string Beleg);
record Batteriegrenze(string Typenschild, string BatterieId, int LadenJeModulA, int EntladenJeModulA, Quelle Quelle);
record Schreibkarte(string Version, IReadOnlyList<Schreibeintrag> Register, IReadOnlyList<Modellfreigabe> Freigaben,
    IReadOnlyList<Batteriegrenze> Batterien) { static Schreibkarte Eingebettet { get; } }
static class Schreibschranke { static IReadOnlySet<ushort> Erlaubt { get; } }

enum Postenstand { Schreibbar, SchonRichtig, Gesperrt }
record Zielwert(string SollwertId, string Wert, RegelStatus Status, Quelle Quelle);
record Schreibposten(Zielwert Ziel, ushort Start, IReadOnlyList<ushort> Vorher, IReadOnlyList<ushort> Nachher,
    Postenstand Stand, string Grund);
record Anlagenbezug(string ModellId, string Seriennummer, string BatterieId, string Batterietyp, int Module);
class Schreibplan(Schreibkarte karte, IReadOnlyList<Modell> modelle, IReadOnlyList<Batterietyp> batterien, bool testversion) {
    IReadOnlyList<Schreibposten> Erstelle(Auslesung auslesung, Anlagenbezug anlage, IReadOnlyList<Zielwert> ziele);
    Schreibposten Rueckweg(Auslesung auslesung, Anlagenbezug anlage, string sollwertId, IReadOnlyList<ushort> alteRohwerte);
}
```

`Rueckweg` stellt die Bits der Maske auf den Stand vor der Änderung. Freigabe, Schranke und der Abstand von 2 % gelten auch hier, ebenso die Stromgrenze. Der übrige Bereich aus der Tabelle gilt nicht, denn der Wert stand schon im Gerät.


`Max` null heisst Stromgrenze. Das Typenschild wird ohne Gross- und Kleinschreibung und ohne Leerzeichen verglichen, sonst genau. Nachher = (Vorher ohne Maske) oder neuer Wert. `Protokoll` ist Register 2. `ImTest` zählt nur, wenn `testversion` wahr ist. Fehlt ein Zielwert, gibt es keinen Posten. Ist das ganze Gerät gesperrt, nennt jeder Posten denselben Grund.

- [ ] Test `Schranke_genau`: `Erlaubt` ist genau 102, 108, 109, 117, 128, 130, 145, 146, 166 bis 177 und 340.
- [ ] Test `Karte_bleibt_in_der_Schranke`: Jedes Register der Karte liegt darin, jeder Eintrag hat mindestens eine Quelle, keine Id steht in der Liste «Nie schreibbar».
- [ ] Test `Karte_passt_zur_Lesekarte`: Start und Anzahl sind für jede Id gleich wie in `deye-register.json`.
- [ ] Test `Fremde_Bits_bleiben`: 172 bis 177 mit 32, 34, 0, 1, 2, 3 ergeben 33, 35, 1, 1, 3, 3.
- [ ] Test `Unerwartetes_oberes_Byte`: 166 mit 12820 ist `Gesperrt`, weil dort bei Niedervolt nur ein Wert stehen darf.
- [ ] Test `Gesperrt_wenn`: Modell unbekannt, Modell von Hand gewählt, Modell nicht freigegeben, andere Protokollversion, `ImTest` ohne Testversion, Modell oder Seriennummer passt nicht zur Anlage, Seriennummer leer, Register nicht gelesen, Wert keine ganze Zahl.
- [ ] Test `Stromgrenze` für lv-15: SE-G5.1 Pro-B mit 2 Modulen 100 A `Schreibbar`, 101 A `Gesperrt`; 4 Module 200 und 201 A; 6 und 8 Module 280 und 281 A. −1 A `Gesperrt`. SE-F16-A mit 1 Modul: Laden 95 und 96 A, Entladen 157 und 158 A. Der Grund nennt Batterie oder Wechselrichter.
- [ ] Test `Ohne_Batteriegrenze_kein_Strom`: Typ leer, «SE-G5.1 Pro», SE-F16-A bei gewählten 5.1-kWh-Modulen, Modulzahl 0. Jeweils sind 108, 109 und 128 `Gesperrt`, die anderen Einstellungen nicht.
- [ ] Test `Kapazitaet_passt_nicht_zur_Modulzahl`: Gerät 200 Ah, Anlage 4 Module zu 100 Ah, Ströme `Gesperrt`.
- [ ] Test `Rueckweg_ueber_Stromgrenze`: Alter Wert 280 A bei 2 Modulen ist `Gesperrt`, mit Hinweis aufs Display.
- [ ] Test `Abstand_stimmt_auch_dazwischen`: Gerät 117 = 20, 166 bis 171 = 30, Ziel 10 und 12. Zuerst ist nur 117 schreibbar, die Nutzungszeiten sind `Gesperrt` mit «Zuerst Batterie schwach ändern». Gerät 5 und 8, Ziel 10 und 12: umgekehrt.
- [ ] Test `Rueckweg`: 146 von 255 zurück auf 62 geht, obwohl nur 255 neu geschrieben wird. 172 mit Bit 5, inzwischen am Display gesetzt, behält dieses Bit. Ohne Freigabe `Gesperrt`.
- [ ] Test `Nur_bestaetigte_Leseregister`: Jede Id einer Modellfreigabe ist in der Lesekarte für dieses Modell «bestätigt» (`Registereintrag.Bestaetigung(modellId)`).
- [ ] Test `Gleicher_Wert`: `SchonRichtig`, wird nicht angeboten.
- [ ] Rot, umsetzen, grün, Commit.

Die Karte beginnt mit einer Freigabe: `lv-15`, `ImTest`, Protokollversion aus dem Testbericht.

## Aufgabe 4: Gerätestand und Änderungsbuch

**Dateien:** `006_aenderungen.sql`, `src/WrAssistent.Daten/Aenderungsbuch.cs`, `docs/sicherung-format.md` (Schemaversion), `Backupdienst.cs` (neue Tabellen im `Abdruck`), Test `AenderungsbuchTests.cs`, `SicherungTests.cs`

**Liefert:**

```csharp
enum Schreibstand { Begonnen, Bestaetigt, NichtUebernommen, Abgelehnt, Ungewiss }
record Geraetestand(Guid Id, Guid AnlageId, DateTimeOffset Zeit, string ModellId, string Seriennummer, string Firmware,
    IReadOnlyDictionary<ushort, ushort> Register);
record Aenderung(Guid Id, Guid AnlageId, Guid GeraetestandId, string SollwertId, string WertStatus, ushort Start,
    IReadOnlyList<ushort> Vorher, IReadOnlyList<ushort> Nachher, IReadOnlyList<ushort>? Gelesen,
    Schreibstand Stand, string Hinweis, DateTimeOffset Begonnen, DateTimeOffset? Beendet, Guid? MachtRueckgaengig);
class Aenderungsbuch(Datenbank db) {
    void Beginne(Geraetestand stand, Aenderung aenderung);     // beides oder nichts
    void Beende(Guid id, Schreibstand stand, IReadOnlyList<ushort>? gelesen, string hinweis, DateTimeOffset zeit);
    IReadOnlyList<Aenderung> Alle(Guid anlageId);
    Geraetestand? Stand(Guid id);
}
```

- [ ] Test `Beginne_ist_nach_Neustart_da`: Datenbank schliessen und öffnen, die Änderung steht auf `Begonnen` und der Gerätestand ist vollständig.
- [ ] Test `Beginne_ganz_oder_gar_nicht`: Unbekannte Anlage, danach gibt es weder Stand noch Änderung.
- [ ] Test `Beende_nur_einmal`: Ein zweites `Beende` wirft `InvalidOperationException`. Es gibt keine Methode zum Löschen einer Änderung.
- [ ] Test `Anlage_loeschen` nimmt Stände und Änderungen mit.
- [ ] Test `Sicherung_enthaelt_Aenderungen`: sichern, wiederherstellen, vergleichen. Test `Ausgelieferte_Datenbank_wird_gehoben` ab Stand 4 mit vorhandenen Daten.
- [ ] Test `Neue_Aenderung_verlangt_Backup`: Nach `Beginne` meldet die Kopfzeile, dass seit dem letzten Backup etwas geändert wurde.
- [ ] Rot, umsetzen, grün, Commit.

## Aufgabe 5: Ablauf einer Änderung

**Dateien:** `Schreibablauf.cs`, ändern `Sitzung.cs`, Test `SchreibablaufTests.cs` gegen die Attrappe

**Liefert:**

```csharp
interface IAenderungsprotokoll {      // die App verbindet es mit dem Aenderungsbuch
    Guid Beginne(Auslesung stand, Schreibposten posten, Guid? machtRueckgaengig);
    void Beende(Guid id, Schreibergebnis ergebnis);
}
enum Ausgang { Bestaetigt, NichtUebernommen, Abgelehnt, Ungewiss }
record Schreibergebnis(Ausgang Ausgang, IReadOnlyList<ushort>? Gelesen, string Hinweis);
class SchreibenAbgebrochen : Exception;      // vor dem Senden, am Gerät ist nichts geändert
class Schreibablauf(Sitzung sitzung, Schreibplan plan, IAenderungsprotokoll protokoll, TimeProvider uhr) {
    Task<Schreibergebnis> FuehreAusAsync(Schreibposten posten, Anlagenbezug anlage,
        CancellationToken ct, Guid? machtRueckgaengig = null);
}
```

Die Sitzung gibt ihre Verbindung nur an `WrAssistent.DeyeSchreiben` weiter (`internal`, `InternalsVisibleTo`). Der Ablauf erstellt den Posten aus der frischen Auslesung neu, beim Zurückschreiben mit `Rueckweg`, und vergleicht ihn mit dem freigegebenen.

- [ ] Test `Reihenfolge`: auslesen, `Beginne`, ein Befehl 0x10, zurücklesen, `Beende`.
- [ ] Test `Speichern_scheitert`: Wirft `Beginne`, geht kein Schreibbefehl hinaus.
- [ ] Test `Inzwischen_geaendert`, `Anderes_Geraet`, `Nicht_schreibbarer_Posten`: `SchreibenAbgebrochen`, kein Schreibbefehl, kein Eintrag.
- [ ] Test `Bestaetigt_aber_ignoriert`: Die Attrappe bestätigt, ändert aber nichts. Nach dreimal Lesen `NichtUebernommen`.
- [ ] Test `Spaet_uebernommen`: Der Wert stimmt erst beim zweiten Lesen, `Bestaetigt`.
- [ ] Test `Geraet_lehnt_ab`: `Abgelehnt`, wenn das Zurücklesen den alten Wert zeigt.
- [ ] Test `Antwort_fehlt_Wert_stimmt`: `Bestaetigt` mit Hinweis. Test `Antwort_und_Lesen_fehlen`: `Ungewiss`. In beiden Fällen genau ein Schreibbefehl.
- [ ] Test `Beende_scheitert`: Der Fehler kommt oben an, die Änderung bleibt auf `Begonnen`.
- [ ] Rot, umsetzen, grün, Commit.

## Aufgabe 6: Reiter «Werte schreiben»

**Dateien:** `SchreibenModell.cs`, `SchreibenAnsicht.axaml`, ändern `Registrierung.cs`, `Geraetezugang.cs`, Test `SchreibenModellTests.cs`, `BilderTests.cs`

- Zuerst liest der Reiter das Gerät frisch aus. Danach steht je Einstellung eine Zeile: Menüpfad, jetzt, neu, Quelle des Sollwerts, Knopf «Schreiben».
- Zielwerte kommen aus bestätigten Sollwerten. Bei offenen Strömen gilt die Eingabe des Installateurs (`Vorgaben`), mit dem Vermerk «offen, vom Installateur».
- Der Knopf öffnet die `Rueckfrage`: «Netzladestrom von 60 A auf 100 A ändern?» mit «Schreiben» und «Abbrechen». Bei Strömen steht die Grenze samt Rechnung dabei, etwa «höchstens 200 A: 4 × 50 A, SE-G5.1 Pro-B». Bei 146 zusätzlich: «Schaltet auch Time of use ein.»
- Vor der ersten Änderung einer Sitzung startet `Backup.Sichere()`. Scheitert es, folgt eine eigene Rückfrage.
- Gesperrte Zeilen nennen den Grund und den Menüpfad zum Einstellen von Hand.
- Nach `NichtUebernommen` und `Ungewiss` sind alle Knöpfe gesperrt, bis neu ausgelesen ist.
- `Bestaetigt` speichert den Istwert mit Herkunft `Ausgelesen`.
- Unten steht der Verlauf mit «Alten Wert zurückschreiben». Änderungen auf `Begonnen` zeigt er als «Ergebnis unbekannt».

- [ ] Test `Ohne_Rueckfrage_kein_Befehl` und `Abbrechen_schreibt_nichts`.
- [ ] Test `Eine_Freigabe_ein_Wert`: Zwei abweichende Werte, einer freigegeben, die Attrappe erhält genau einen Befehl.
- [ ] Test `Doppelklick`: genau ein Befehl. Test `Verlassen_waehrend_des_Schreibens`: Der Rahmen wartet das Ergebnis ab.
- [ ] Test `Offener_Strom_ohne_Eingabe`: keine Zeile zum Schreiben. Test `Offener_Strom_mit_Eingabe`: Vermerk sichtbar und in der Änderung gespeichert.
- [ ] Test `Ungewiss_sperrt_bis_zum_Auslesen`, `Backup_scheitert_fragt_nach`, `Alter_Wert_zurueck`, `Unterbrochene_Aenderung_wird_gezeigt`.
- [ ] Bilder für Normalfall, gesperrtes Modell und ungewisses Ergebnis. Rot, umsetzen, grün, Commit.

## Aufgabe 7: Änderungen im Protokoll

**Dateien:** `ProtokollDaten.cs`, `Bericht.cs`, `ProtokollTests.cs`

**Liefert:** `ProtokollDaten` erhält `IReadOnlyList<Aenderung> Aenderungen`. Der Abschnitt «Änderungen am Gerät» zeigt Zeit, Einstellung, vorher, neu, zurückgelesen und Ergebnis.

- [ ] Test `Aenderungen_im_Bericht` mit allen fünf Ständen, `Begonnen` erscheint als «Ergebnis unbekannt». Test `Ohne_Aenderungen_kein_Abschnitt`. Test `Offener_Wert_ist_gekennzeichnet`.
- [ ] Rot, umsetzen, grün, Commit.

## Aufgabe 8: Schreibtest am 15-kW-Gerät

Zuerst eine unabhängige Prüfung des ganzen Branches mit superpowers:requesting-code-review. Dann entsteht die Testversion nach der Dauerregel: Repository auf fremden Code prüfen, erst danach bauen. Sie trägt «Testversion» im Namen und in der Kopfzeile und geht nur an Guy.

**Ablauf vor Ort, im normalen Betrieb am Netz**

- [ ] Werte vom Display fotografieren, Testbericht speichern, Backup erstellen.
- [ ] Mit aktivierter Sperre «Lock all changes» einen Wert schreiben. Notieren, ob das Gerät ihn annimmt.
- [ ] Für jede der acht freigegebenen Einstellungen, eine nach der anderen (Entscheid vom 27.12.2026: ohne Lade-, Entlade- und Netzladestrom, die Testversion sperrt sie):
  1. Am Display leicht abweichend einstellen und neu auslesen.
  2. Mit der App den Sollwert schreiben und am Display vergleichen.
  3. Mit der App den alten Wert zurückschreiben und am Display vergleichen.
  4. Den Wert vom Anfang wieder einstellen.
- [ ] Vor den Strömen Typenschild und Modulzahl der Batterie vor Ort prüfen. Ohne belegte Grenze entfällt der Test der Ströme.
- [ ] Nur wenn die Stromgrenze es erlaubt: den Ladestrom einmal über 185 A setzen und zurück. Sonst entfällt dieser Punkt.
- [ ] Prüfen, dass das Gerät keine Störung meldet und weiterläuft.
- [ ] Am Schluss neu auslesen. Ausser Messwerten und Uhrzeit ist jedes Register gleich wie am Anfang, besonders 178 bis 193.
- [ ] Wenn der Installateur einen Neustart für vertretbar hält: neu starten und nochmals auslesen. Ein geschriebener Wert bleibt erhalten.

**Abbruch:** Beim ersten unerwarteten Wert oder einer Störmeldung nichts weiter schreiben, die alten Werte am Display einstellen und melden.

Nur was hier bestanden hat, wechselt in `deye-schreiben.json` für `lv-15` auf `Frei`, mit Datum und Protokollversion als Beleg. Der Rest wird aus der Freigabe entfernt.

## Aufgabe 9: Geführter Schreibtest

Damit der Ablauf aus Aufgabe 8 vor Ort nicht auf Papier steht, führt die Testversion durch den Test und hält ihn fest.

**Dateien:** `src/WrAssistent.App/Schreiben/Testlauf.cs`, `Testblatt.cs`, `SchreibenModell.Test.cs`, `SchreibenAnsicht.axaml`, `Aenderungsbuch.Merke`

- Ohne begonnenen Schreibtest schreibt die Testversion nichts. «Schreibtest beginnen» speichert alle gelesenen Register als Anfang, auch 141 und 178 bis 193.
- Nach jeder Änderung fragt die App, ob das Display den neuen Wert zeigt. Vorher schreibt sie nichts weiter.
- «Nein», oder ein zurückgelesener Wert, der weder alt noch neu ist, stoppt den Test. Dann schreibt die App nichts mehr, auch nicht zurück, und nennt die Werte vom Anfang zum Einstellen am Display. Weiter geht es nur mit einem neuen Schreibtest.
- Reihenfolge nach dem Prüfbericht: Max Solarstrom, Prozentwerte und Kapazität, Schalter, Nutzungszeiten und Wochentage, Ströme zuletzt. Die App schlägt die nächste Einstellung vor, erzwingt sie aber nicht.
- «Bestanden» heisst: geschrieben, am Display bestätigt, alter Wert zurückgeschrieben, am Display bestätigt.
- «Mit dem Anfang vergleichen» liest neu aus und nennt jedes Register, das anders ist als am Anfang. Eine spätere Änderung macht den Vergleich ungültig.
- Das Testblatt ist eine Textdatei ohne Seriennummer und IP-Adresse. Es enthält auch die Rohwerte vom Anfang und ersetzt damit den Testbericht mit Register 141.
- Gespeichert wird ohne neue Migration: Gerätestände in `geraetestaende`, der Rest unter `schreibtest.<Anlage>` in `einstellungen`, dort nur Kennungen und Zeiten.

- [ ] Tests in `TestlaufTests` und `SchreibtestTests`, dann umsetzen. Alle bisherigen Tests bleiben grün.

## Abnahme

Etappe 3 ist fertig, wenn am 15-kW-Gerät jede freigegebene Einstellung geschrieben, zurückgelesen, am Display bestätigt und im Protokoll dokumentiert ist und Guy sie abgenommen hat.

Jedes weitere Modell braucht einen bestätigten Lesetest, die Klärung seiner Register und einen eigenen Schreibtest nach Aufgabe 8.
