# Einstellungen ausbauen

**Ziel:** Was der Installateur sonst immer wieder eintippt oder am Laptop schlecht liest, stellt er einmal unter «Einstellungen» ein.

**Wunsch (Guy, 27.12.2026, bestätigt):** Firmendaten im PDF, eigene Standardwerte, grössere Schrift und dunkle Ansicht, Ablageort für PDF. Alles Weitere hier ist Claudes Auslegung und «offen», bis Guy es gesehen hat. Baut auf dem Demo-Modus auf ([plan-demo.md](plan-demo.md)).

## Was es gibt

| Karte | Verhalten | Gespeichert |
| --- | --- | --- |
| Firmendaten | Name, Adresse, Telefon, Logo. Stehen oben auf der ersten Seite jedes neuen PDF. Alles freiwillig. | Datenbank, `einstellungen`, Schlüssel `firma`. Damit im Backup. |
| Eigene Standardwerte | Liste der gemerkten Werte, ändern und löschen. | Datenbank, `vorgaben` wie bisher |
| Ansicht | Hell oder dunkel. Schrift normal, gross (115 %), sehr gross (130 %). | `laptop.json` im Datenordner |
| PDF | Fester Ordner und eine von drei Formen des Dateinamens. | `laptop.json` im Datenordner |

## Regeln

- **Keine neue Migration.** Firmendaten passen in die Tabelle `einstellungen`.
- `laptop.json` gehört zu diesem Rechner und kommt nicht ins Backup: Bildschirm und Ordner sind am nächsten Laptop andere. Fehlt die Datei oder ist sie unlesbar, gelten die Vorgaben der App.
- **Firmendaten nur lokal.** In Code, Tests und Demo stehen erfundene. Die Demo hat ihre eigene Datenbank und zeigt die echten darum nie.
- **Eigene Standardwerte bleiben «offen».** Ändern läuft durch dieselbe Prüfung wie das Eintippen in der Einrichtung (`Werteingabe.Pruefe`). Die Regeldaten ändern sich nie. Gibt es zur Kombination inzwischen einen bestätigten Sollwert, lässt sich der gemerkte nur noch löschen.
- Ein geänderter Wert war vielleicht nie an einem Gerät. Die App sagt darum «Dein gemerkter Wert vom …» statt «Zuletzt von dir eingestellt am …».
- **Ein fester Ordner überschreibt nichts.** Gibt es die Datei schon, heisst die neue `…_2.pdf`. Ist der Ordner nicht erreichbar, fragt die App wie bisher nach dem Ort. «An einem anderen Ort speichern» gibt es weiterhin.
- In der Demo gelten Ansicht und Schrift, der PDF-Ordner nicht: Beispiele sollen nicht zwischen echten Protokollen liegen.
- Vergrössert wird die ganze Oberfläche, nicht nur der Text. So passt alles zusammen, und schmale Fenster brechen um wie bisher.
- Farben hängen an Namen mit Bedeutung. Text auf farbigem Grund hat eigene Namen (`AufDunkel`, `AufSonne`), weil sich der Grund im Dunkeln nicht mitdreht. Ein Test misst den Kontrast in beiden Ansichten.

Bewusst nicht einstellbar: Sollwerte und Regeln, die Sperren beim Schreiben, Netzcode und Netzschutz.

## Teile

| Teil | Datei | Test |
| --- | --- | --- |
| Firmendaten | `Daten/FirmaSpeicher.cs`, `Protokoll/Firmenlogo.cs`, Kopf in `Bericht.cs` | `FirmaSpeicherTests`, `ProtokollTests` |
| Dateiname | `Protokoll/Dateiname.cs` | `ProtokollTests` |
| Laptop | `App/Laptop.cs`, `App/Pdfziel.cs` | `EinstellungenTests` |
| Seite | `EinstellungenModell.cs`, `EinstellungenAnsicht.axaml` | `EinstellungenTests`, `BilderTests` |
| Farben | `Stile/Farben.axaml`, `Stile/Gestaltung.axaml` | `FarbenTests`, `BilderTests` |

**Zu prüfende Grenzfälle:** Logo ist keine Bilddatei, sehr gross, durchsichtig oder gedreht; `laptop.json` kaputt oder nicht schreibbar; Ordner fehlt beim Speichern; gleicher Anlagename am selben Tag; Wert über der Grenze des Geräts; Wechsel in die Demo und zurück; Auswahllisten bei grosser Schrift.
