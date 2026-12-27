# Demo-Modus

**Ziel:** Die App lässt sich mit erfundenen Kunden und Anlagen zeigen und ausprobieren, ohne die echten Daten zu berühren. Vorbild ist der Demo-Modus im Release Master.

**Wunsch (Guy, 27.12.2026, bestätigt):** ein- und ausschaltbar unter «Einstellungen». Alles Weitere hier ist Claudes Auslegung und «offen», bis Guy es gesehen hat.

## Ablauf

1. Neuer Bereich «Einstellungen» in der Kopfzeile, mit der Karte «Demo-Modus».
2. «Demo einschalten» legt nach einer Rückfrage eine eigene Datenbank mit Beispielen an und wechselt dorthin. Ein Band auf jeder Seite sagt, dass alles erfunden ist, und führt zurück.
3. «Demo-Daten zurücksetzen» legt die Beispiele neu an.
4. «Demo-Modus beenden» löscht die Demo-Daten und öffnet wieder die echten.

Der Modus übersteht einen Neustart.

## Regeln

- Die Demo liegt im Ordner `demo` im Datenordner, mit eigener Datenbank und eigenen Fotos. Die echte Datenbank ist währenddessen geschlossen. In ihr steht auch nicht, ob die Demo läuft: Das zeigt allein der Ordner. So ändert sich weder an den Daten noch am Backup etwas.
- Gebaut wird in `demo-neu`, erst fertig heisst der Ordner `demo`. Ein abgebrochener Bau zählt darum nie. Beendet wird zuerst durch Umbenennen, dann durch Löschen. Reste räumt der nächste Start weg.
- Lässt sich die Demo beim Start nicht öffnen, öffnet die App die echten Daten und sagt es.
- «Cloud», «Backup», «Datenschutz» und «Update» betreffen die echten Daten und sind in der Demo gesperrt. Das tägliche Backup macht so lange Pause.
- Die Demo greift nie auf das Netz zu. «Gerät auslesen», «Geräteinfo» und «Live» zeigen ein simuliertes Gerät. Es kann nur gelesen werden, «Werte schreiben» der Testversion fehlt.
- Einstellungen des simulierten Geräts kommen aus den Regeln mit Quelle. Wo die Regeln offen sind, meldet es keinen Wert. Messwerte sind erfunden.
- PDF aus der Demo tragen auf jeder Seite «DEMO» und beginnen im Dateinamen mit `DEMO_`. Der Testbericht sagt in der ersten Zeile, dass er kein echtes Gerät zeigt.

## Verworfen

- Beispiele in die echte Datenbank legen und später wieder löschen: Sie kämen ins Backup, und ein Fehler beim Löschen träfe echte Kunden.
- Ein Merker in der echten Datenbank: Die Kopfzeile hielte ihn für eine Änderung seit dem letzten Backup.
- «DEMO» eintippen wie im Release Master: Dort betrifft der Wechsel alle Benutzer, hier nur einen. Eine Rückfrage genügt.

## Teile

| Teil | Datei | Test |
| --- | --- | --- |
| Ordner, Bau, Ende, Reste | `Demo/Demomodus.cs` | `DemomodusTests.cs` |
| Beispiele | `Demo/Demodaten.cs` | `DemomodusTests.cs` |
| Simuliertes Gerät | `Demo/Demogeraet.cs`, `Demo/Demozugang.cs` | `DemogeraetTests.cs` |
| Wechsel | `Hauptfenster.axaml.cs`, `Anwendungsstart.cs` | `DemomodusTests.cs` |
| Seiten | `EinstellungenAnsicht.axaml`, `DemosperreAnsicht.axaml`, Band in `HauptAnsicht.axaml` | `DemomodusTests.cs`, `BilderTests.cs` |
| «DEMO» im PDF | `ProtokollErsteller.cs` | `ProtokollTests.cs` |

**Zu prüfende Grenzfälle:** Bau scheitert, Reste eines abgebrochenen Baus, beschädigte Demo beim Start, Wechsel während einer Änderung am Gerät, Backup-Passwort nur für die Sitzung, echte Dateien vorher und nachher Byte für Byte gleich.
