# Plan Jahreskontrolle mit Bericht

**Ziel:** Der Installateur liest eine bestehende Anlage aus, sieht, was sich seit dem letzten Stand geändert hat,
hakt ab, was nur am Display zu sehen ist, und erhält einen Kontrollbericht als PDF im Verlauf des Kunden.

**Entwurf:** Mockup, Seite «Entwurf 5, Jahreskontrolle» (von Guy am 27.12.2026 freigegeben: «so bauen»).

**Aufbau:** Ein neuer Reiter «Kontrolle» bei der Anlage. Er benutzt die bestehende Verbindung (`Geraetezugang`,
`Sitzung.LiesAsync`, `Sitzung.InfoAsync`), ändert am Auslesen nichts und speichert erst beim Abschluss.

## Feste Regeln

- Die Kontrolle liest nur. Kein Code in diesem Plan schreibt auf ein Gerät.
- Verglichen wird ein Wert nur, wenn sein Register für das Modell «bestätigt» ist
  (`Registereintrag.Bestaetigung(modellId)`). Das trifft heute nur auf das 15-kW-Gerät zu. Alles andere steht
  unter «Am Gerät ansehen».
- Keine Sollwerte erfinden. Verglichen wird mit dem, was die App früher von diesem Gerät gespeichert hat
  (letzte Kontrolle, sonst die gespeicherten Istwerte). Fehlt beides, gibt es für den Wert keinen Vergleich.
- Meldet das Gerät eine andere Seriennummer oder ein anderes Modell als die Anlage, gibt es keinen Vergleich,
  nur den Hinweis, das unter «Gerät auslesen» zu klären.
- Oberfläche Deutsch, Schweizer Rechtschreibung. Keine neuen Pakete. Migrationen 001 bis 007 bleiben, wie sie sind.

## Offen (Annahmen)

- Was der Installateur am Gerät sonst anschaut: Die Liste «Eigene Punkte» ist in der App änderbar. Vorgabe sind
  die drei Platzhalter aus dem Entwurf (Gerät und Kabel, Lüftung, Notstrom).
- Ob der Kunde den Bericht bekommt: Der Bericht ist wie das Einstellprotokoll für die eigene Ablage gebaut.
- Abstand der Kontrollen: Die Erinnerung schlägt ein Jahr vor und lässt sich abwählen.

## Aufgaben

1. **Datenbank.** Migration `008_kontrollen.sql`: Tabelle `verlauf` neu aufbauen, damit die Art
   `Kontrollbericht` erlaubt ist (Daten und PDF bleiben), dazu Tabelle `kontrollen` (id, anlage_id, zeit, stand
   als JSON). `Verlaufsart.Kontrollbericht`. `KontrollSpeicher`: `Merke`, `Letzte(anlageId)`. Tests: Umstellung
   von Stand 7 behält Einträge samt PDF; Speichern, Lesen, Löschen mit der Anlage.
2. **Vergleich.** `Kontrollvergleich.Baue(...)` in der App, ohne Oberfläche testbar: Zeilen mit früherem Wert,
   heutigem Wert und Ergebnis (gleich, geändert, kein früherer Wert, am Display ansehen). `Kontrollstand`
   (Werte, Firmware, Zähler) als JSON für das nächste Jahr. Tests mit der Geräteattrappe.
3. **Modell.** `KontrolleModell`: Start, Auslesen, Änderungen beurteilen («Ist so gewollt», «Stelle ich am
   Display zurück»), Meldungen, Batterie, Gerät mit Uhr, Zähler mit «Seither», Liste zum Abhaken, Abschluss mit
   Ergebnis, Bemerkung und Erinnerung in einem Jahr.
4. **Bericht.** `Kontrollbericht` im Projekt Protokoll (MigraDoc wie das Einstellprotokoll), im Demo-Modus mit
   Stempel. Ablage im Verlauf als «Kontrollbericht».
5. **Ansicht.** `KontrolleAnsicht.axaml` nach dem Entwurf, nur mit Stilen aus `Gestaltung.axaml`. Reiter in
   `Registrierung.cs`. Bilder in `BilderTests`.
6. **Prüfen.** Ganze Lösung in beiden Varianten (`Release` und `-p:Schreibtest=true`), Bilder ansehen.

## Worauf die Prüfung achtet

- Gerät antwortet nicht oder nur teilweise: kein Absturz, klare Meldung, nichts gespeichert.
- Erste Kontrolle ohne früheren Stand: kein «geändert», Zähler ohne «Seither».
- Anlage ohne Kunde: kein Angebot für eine Erinnerung, der Bericht wird trotzdem abgelegt.
- Seite verlassen mit begonnener Kontrolle: Rückfrage, weil sonst alles verloren ist.
- Zweite Kontrolle am selben Tag: ersetzt Bericht und Stand der ersten.
