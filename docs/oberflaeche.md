# Oberfläche

Aussehen nach Entwurf 3. Der Rahmen steht, weitere Ansichten melden sich nur an.

## Eine Ansicht anmelden

Bereiche stehen in der Kopfzeile, Reiter bei einer Anlage. Beide kommen in `Registrierung.cs`, je mit Id, Name, Reihenfolge und einer Funktion, die das Modell baut. Die Vorlage entsteht aus den beiden Typen von selbst. `HauptModell` und `HauptAnsicht` bleiben, wie sie sind.

```csharp
.Bereich<SicherungModell, SicherungAnsicht>(BereichId.Backup, "Backup", 20, haupt => new SicherungModell(haupt))
.Reiter<EinrichtungModell, EinrichtungAnsicht>(ReiterId.Einrichtung, "Einrichtung", 20,
    (haupt, anlage) => new EinrichtungModell(haupt, anlage),
    sichtbar: a => a is { Art: Anlagenart.Neu, EinrichtungMoeglich: true })
```

Seiten ohne eigenen Knopf in der Kopfzeile, etwa der Kunde oder «Neue Anlage», melden mit `.Seite<TModell, TAnsicht>()` nur ihre Vorlage an. Der Rahmen öffnet sie mit `OeffneKunde`, `NeuerKunde`, `NeueAnlage` und `NeueAnlageFuer`.

- `sichtbar` wird nach jeder Änderung der Eckdaten neu gefragt.
- Knöpfe wie «Einrichtung starten» oder «Zum Protokoll» erscheinen, sobald der Reiter mit der Id aus `ReiterId` angemeldet ist.
- Jeder Reiter hat seinen eigenen Modelltyp. Zwei Reiter mit demselben Typ bekämen dieselbe Ansicht.

## Testversion zum Schreiben

`dotnet run --project src/WrAssistent.App -p:Schreibtest=true` startet die getrennte Testversion von Etappe 3. Nur sie enthält den Ordner `Schreiben` und den Reiter «Werte schreiben». Name und Datenordner kommen aus `Anwendung.Name`. Getestet wird sie mit `dotnet test WrAssistent.sln -p:Schreibtest=true`. In die normale App kommt nichts aus diesem Ordner, auch kein Verweis darauf.

## Ansichtsmodelle

- `ObservableObject` mit `[ObservableProperty]` und `[RelayCommand]` aus CommunityToolkit.Mvvm. Ein Modell kennt kein Fenster und lässt sich ohne eines testen.
- Datenbank, Regeln und Uhr liegen in `haupt.Dienste`.
- Jedes Öffnen baut ein frisches Modell. Wer Zeitgeber oder Verbindungen hält, setzt `IDisposable` um: Beim Verlassen ruft der Rahmen `Dispose` auf.
- Wer ungespeicherte Eingaben haben kann, setzt `IUngespeichert` um. Der Rahmen fragt dann vor dem Verlassen und vor dem Schliessen nach.
- Wer Textfelder hat, setzt `IMitEingaben` um und prüft beim Tippen nur. Der Rahmen ruft `UebernimmEingaben()` auf, wenn ein Textfeld den Fokus verliert (bei einem Mausklick erst beim Loslassen, damit sich darunter nichts verschiebt), bei Enter und vor jedem Verlassen und Schliessen. Sonst bliebe von «108» die gültige «10» gespeichert.
- Der Rahmen bietet `OeffneAnlage`, `OeffneReiter`, `OeffneBereich`, `Frage` (Rückfrage über der Seite), `Meldung` (Hinweis oben) und `Sicherung` (Stand in der Kopfzeile).
- `AnlageModell` liefert `Eckdaten`, `Schritte`, `Sollwerte` und `Fortschritt` der offenen Anlage. Eckdaten sind nach jeder Auswahl und nach dem Verlassen eines Textfelds gespeichert, sofern sie gültig sind.
- `haupt.Kunden` und `haupt.Anlagen` sind die geladenen Listen, `GewaehlterKunde` gehört zur offenen Anlage. Anlagen ohne Kunde gibt es nur aus älteren Versionen, neue verlangen einen.
- Der Verlauf eines Kunden (`Verlaufszeile.Baue`) entsteht aus Protokollen und Besuchen (`Dienste.Verlauf`), aus den Fotos und aus dem Stand der Einrichtung. Protokolle schreibt `Protokollablage`, die auch das PDF in der Datenbank behält. Wer eine neue Art Protokoll baut, geht denselben Weg.
- `haupt.Schutz` weiss, ob Windows die Festplatte verschlüsselt. Nur der eindeutige Wert gilt als geschützt, alles andere heisst «unklar» oder «nicht geschützt». In Tests ist es `Testschutz`.
- `haupt.Backup` erstellt die Sicherungen und kennt den Stand. Die Kopfzeile folgt ihm. Gestartet wird die tägliche Sicherung vom Fenster (`Backup.Pruefe`, beim Start und jede Minute). `Daten` und `Ziel` sagen, ob seither etwas geändert wurde und ob die Datei noch da ist. Der Haken in der Kopfzeile verlangt beides.
- `UpdateModell` holt neue Versionen über `IUpdates`, siehe [plan-update.md](plan-update.md). In Tests ist es `Testupdates`.
- `CloudModell` liest Anlagen aus Deye Cloud und Solarman über `ICloudzugang`, siehe [plan-cloud.md](plan-cloud.md). Zugangsdaten stehen nur in `Dienste.Cloud`, nie in der Datenbank. In Tests ist es `Testcloud`. Ausser Update und Cloud geht nichts in der App ins Internet, und auch diese nur auf Knopfdruck.
- Das Gerätepasswort liegt nur in `Dienste.Geraetepasswort` (Tresor «Geraet»), nie in der Datenbank. `Geraetepasswortfeld` zeigt es in der Einrichtung und unter «Einstellungen», in der Demo fehlt es. In Code, Tests und Bildern steht nie das echte.
- `FirmwareModell` zeigt die Firmware aller Anlagen, siehe [plan-firmware.md](plan-firmware.md). Geöffnet wird die Seite mit `haupt.OeffneFirmware()`. Wer ein Gerät liest und den Stand behalten will, ruft `Firmwarevergleich.Merke` auf. `Supportanfrage` öffnet höchstens das E-Mail-Programm und verschickt nichts.
- `haupt.IstDemo` heisst: Es sind die erfundenen Daten des Demo-Modus offen, siehe [plan-demo.md](plan-demo.md). Betrifft ein neuer Bereich oder Reiter die echten Daten, das Internet oder schreibt er auf ein Gerät, meldet man ihn mit `imDemo: false` an. Den Zugang zum Gerät immer über `Zugang(h, a)` in `Registrierung.cs` holen, sonst ginge die Demo ins Netz.
- `haupt.Laptop` sagt, wie dieser Rechner eingestellt ist: dunkel, Schriftgrösse, Ordner und Name für PDF. Geändert wird nur mit `SpeichereLaptop(...)`. Die Werte stehen in `laptop.json` neben der Datenbank und darum nicht im Backup.
- Wohin ein PDF kommt, sagt `Pdfziel.Bestimme(...)`: in den festen Ordner oder ins Dateifenster. Im festen Ordner wird nie eine Datei ersetzt.
- Die Firmendaten liegen in der Datenbank (`Dienste.Firma`) und kommen in den Kopf der PDF. Es sind echte Personendaten, in Tests und Bildern stehen nur erfundene.
- `haupt.Dialoge` öffnet die Auswahl für Dateien, Fotos und Ordner, in Tests ist es `Testdialoge`. Dateien zum Weitergeben schreibt `Dateiablage`, erst daneben und dann an ihren Platz.
- Sollwerte, Schritte und Prüfung immer über `Auswahl` holen, nie direkt vom Herstellermodul: Neue Anlagen beginnen mit unvollständigen Eckdaten.
- Entscheide immer über `Dienste.Entscheide.Gueltige` lesen, nie direkt aus der Datenbank: Ein Entscheid gilt nur für den Istwert und den Sollwert, zu denen er getroffen wurde.
- Getippte Werte liest `Werteingabe`, für Einrichtung, Eckdaten und Prüfung gleich.
- Bestätigt die Einrichtung einen Schritt, speichert sie mit `Dienste.Entscheide.BestaetigeSchritt` und ruft danach `Nachpruefung.Bestaetigt(...)` auf. Das notiert die bestätigten Sollwerte samt Status. Gelten später andere, durch neue Eckdaten oder neue Regeln, ist der Schritt «nochmals zu prüfen» und zählt im `Fortschritt` nicht als erledigt.

## Stile

Die Farben stehen in `Stile/Farben.axaml`, je für die helle und die dunkle Ansicht, alles andere in `Stile/Gestaltung.axaml`. In den Ansichten kommen keine eigenen Farben oder Schriften dazu.

| Element | Klassen |
| --- | --- |
| Titel (`TextBlock`) | `titel-gross` 54, `titel-schritt` 42, `titel-warnung` 40, `titel-seite` 32, `titel-abschnitt` 26, `titel-karte` 23 |
| Text (`TextBlock`) | `text`, `neben` (grau), `feld` (Beschriftung), `fehler`, `wert`, `wert offen`; dazu `gross`, `klein`, `auf-nacht` |
| Knopf (`Button`) | `primaer`, `sekundaer`, `akzent` (gelb, auf dunklem Grund), `link`; dazu `primaer gross`, `sekundaer quadrat`, `link gefahr` |
| Auswahl (`RadioButton`) | `wahl`, mehrzeilig `wahl links` |
| Fläche (`Border`) | `karte`, `nacht` (dunkel), `hinweis` (gelb), `warnung` (rot), `warnung gross`, `schutz` mit `gut` oder `schlecht` |
| Tabelle | `Border.tabellenkopf`, `ItemsControl.tabelle`, darin je Eintrag `Border.zeile` |
| Fortschritt | `Fortschrittszellen` (Steuerelement) oder `Border.zelle` mit `erledigt`, `aktuell`, `auf-nacht` |
| Ungültige Eingabe (`TextBox`) | `ungueltig` |

Farben heissen `Tinte`, `TinteNeben`, `Grund`, `Flaeche`, `Nacht`, `NachtNeben`, `NachtLinie`, `Blau`, `BlauHell`, `Sonne`, `Rahmen`, `Linie`, `HinweisGrund`, `WarnungGrund`, `OffenText` und `FehlerText`. Dazu kommen `BlauText` für blaue Schrift auf hellem Grund, `AufDunkel` für Text auf Blau oder Nacht und `AufSonne` für Text auf Gelb. Schriften: `SchriftText` und `SchriftTitel`.

Farben immer mit `DynamicResource` verwenden, sonst bleibt die Stelle beim Umschalten auf die dunkle Ansicht hell. `FarbenTests` misst den Kontrast in beiden Ansichten.

Die Schriftgrösse vergrössert die ganze Oberfläche, nicht nur den Text. Eine neue Ansicht muss darum auch bei 1024 × 640 mit «Sehr gross» Platz haben, das zeigen die Bilder mit `-dunkel` im Namen.

Spalten, die auf schmalen Fenstern umbrechen, macht `FlexPanel` mit `Flex.Basis` und `Flex.Grow`, gleich wie im Entwurf. Rollen tut der Rahmen. Jedes Eingabefeld bekommt `AutomationProperties.Name`.

## Testen

`Testumgebung` legt eine Datenbank in einem eigenen Ordner an und gibt das `HauptModell` dazu. Reine Modelltests brauchen `[Fact]`, Tests mit Fenster `[AvaloniaFact]`.

```csharp
using var t = new Testumgebung();
var modell = t.Oeffne(t.Lege());
var fenster = t.Zeige(1024, 640);
Assert.Contains("240 A", fenster.Texte());
```

`BilderTests` zeichnet die wichtigsten Zustände, einmal hell und einmal dunkel (kleines Fenster mit sehr grosser Schrift), und meldet abgeschnittene Texte. Neue Ansichten kommen dort als Fall dazu. Die Bilder landen als PNG im Ordner aus `WR_BILDER`:

```
WR_BILDER=/tmp/bilder dotnet test tests/WrAssistent.App.Tests
```
