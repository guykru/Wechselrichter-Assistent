# Kundenverwaltung: Umsetzungsplan

26\. Dez. 2026

> **Für Agenten:** Pflicht-Skill superpowers:executing-plans, Aufgabe für Aufgabe, mit superpowers:test-driven-development. Vor jedem «fertig» superpowers:verification-before-completion.

**Ziel:** Die App verwaltet mehrere Kunden mit je einer oder mehreren Anlagen, samt Verlauf mit Protokollen, Fotos und Besuchen.

**Aufbau:** Migration 005 ergänzt Kunden, Zuordnung und Verlauf. Die Startseite gruppiert die Anlagen nach Kunden. Dazu kommen die Seiten «Kunde», «Neue Anlage» und «Datenschutz».

**Grundlage:** Entwurf 4, Seite «Kunden» im [Mockup](https://claude.ai/artifact/NuSx6MvVHkVesB4cPZ3zo1#page-kunden)

## Entschieden (Guy, 26. Dez. 2026)

- Die Kundenverwaltung wird gebaut wie gezeichnet.
- Schutz der Kundendaten: Windows verschlüsselt die Festplatte, die App prüft und warnt. Kein App-Passwort.

## Ansätze

| Frage | Gewählt | Verworfen |
| --- | --- | --- |
| Wo gehört der Kunde hin? | Eigene Tabelle, `anlagen.kunde_id` darf leer sein | Kundenname als Text bei der Anlage: Tippfehler ergäben zwei Kunden |
| Wo liegen die Protokolle? | Als BLOB in der Datenbank | Eigener Ordner: bräuchte Änderungen an Tausch, Sicherung und Wiederherstellung |
| Was geschieht mit alten Anlagen? | Bleiben «Noch ohne Kunde», bis sie zugeordnet sind | Automatisch aus dem Anlagennamen Kunden bilden: wäre geraten |

## Vorgaben

- Migrationen 001 bis 004 bleiben unverändert. Die Umstellung verliert nichts.
- Vor der Umstellung entsteht eine Kopie der Datenbank über die Backup-Funktion von SQLite. Höchstens zwei Kopien bleiben. Gelingt die Kopie nicht, wird nicht umgestellt.
- Alte Sicherungen bleiben lesbar. Das Sicherungsformat ändert sich nicht.
- Pflicht ist beim Kunden nur der Name.
- «Wie eine andere Anlage» übernimmt nur Eckdaten. Seriennummern, Firmware, Verbindung, abgelesene Werte, Schritte, Fotos und Bemerkungen beginnen leer.
- Kein Wert zur Festplatte wird geraten: Ist der Zustand nicht sicher bekannt, steht «unbekannt» da.
- Nur erfundene Daten in Tests und Repository. Schweizer Rechtschreibung.

## Heikle Fälle

1. Anlage, Fotos und Verbindung im Stand 004: nach der Umstellung alles da (Aufgabe 1).
2. Alte Sicherung wiederherstellen: Die Umstellung im Arbeitsordner hinterlässt dort keine Kopie (Aufgabe 1).
3. Eckdaten speichern darf die Zuordnung zum Kunden nicht löschen (Aufgabe 1).
4. Dasselbe Protokoll am selben Tag mehrmals gespeichert: Im Verlauf steht nur das letzte (Aufgabe 2).
5. Kunde löschen, während eine Fotodatei offen ist: Die Meldung nennt die Datei (Aufgabe 4).

## Aufgabe 1: Kunden und Umstellung

**Dateien:** `Migrationen/005_kunden.sql`, `Kundenspeicher.cs`, `Altkopien.cs`, `Datenbank.cs`, `Wiederherstellung.cs`, `FotoSpeicher.cs` (alle in `WrAssistent.Daten`), Tests dazu

```csharp
record Kunde(Guid Id, string Name, string Adresse, string Telefon, string Email, string Notiz);
class KundenSpeicher(Datenbank db) {
    IReadOnlyList<Kunde> Alle(); void Speichere(Kunde k); void Loesche(Guid id);   // samt Anlagen und Verlauf
    IReadOnlyDictionary<Guid, Guid> Zuordnung(); void OrdneZu(Guid anlageId, Guid kundeId);
}
record Altkopie(string Pfad, DateTime Zeit, Altkopieart Art);   // VorUmstellung, VorWiederherstellung
class Altkopien(string ordner) { IReadOnlyList<Altkopie> Alle(); void LoescheAlle(); }
```

- [ ] Tests für Umstellung, Kopie, Speichern, Löschen
- [ ] Umsetzen, Datenbanktests grün, Commit

## Aufgabe 2: Verlauf und Backup

**Dateien:** `Verlaufspeicher.cs`, `Protokollablage.cs`, `AbschlussModell.cs`, `PruefungModell.cs`, `Backupdienst.cs`, `Selbsttest.cs`

```csharp
enum Verlaufsart { Besuch, Einstellprotokoll, Pruefbericht }
record Verlaufseintrag(Guid Id, Guid? KundeId, Guid? AnlageId, Verlaufsart Art, DateTimeOffset Zeit, string Text, string Dateiname);
class VerlaufSpeicher(Datenbank db) {
    IReadOnlyList<Verlaufseintrag> Alle(); IReadOnlyList<Verlaufseintrag> Kunde(Guid kundeId);
    void NotiereBesuch(...); void SpeichereProtokoll(Verlaufseintrag e, byte[] pdf); byte[]? Pdf(Guid id); void Loesche(Guid id);
}
```

Ein Eintrag gehört zu einer Anlage oder, wenn keine gewählt ist, zum Kunden. So zieht der Verlauf mit, wenn eine Anlage den Kunden wechselt.

- [ ] Tests, auch Sicherung und Wiederherstellung mit Kunden und Protokoll
- [ ] Umsetzen, Commit

## Aufgabe 3: Startseite nach Kunden

**Dateien:** `StartModell.cs`, `StartAnsicht.axaml`, `Kundengruppe.cs`, `Zuordnung.cs`, `HauptModell.cs`, `Registrierung.cs`

- [ ] Tests für Gruppen, Suche, Filter, Zuordnen
- [ ] Umsetzen, Commit

## Aufgabe 4: Kundenseite

**Dateien:** `KundeModell.cs`, `KundeAnsicht.axaml`

- [ ] Tests für Kontakt, Löschen, Besuch, Verlauf, PDF öffnen
- [ ] Umsetzen, Commit

## Aufgabe 5: Neue Anlage

**Dateien:** `NeueAnlageModell.cs`, `NeueAnlageAnsicht.axaml`

- [ ] Tests, was übernommen wird und was leer beginnt
- [ ] Umsetzen, Commit

## Aufgabe 6: Datenschutz

**Dateien:** `Festplattenschutz.cs`, `DatenschutzModell.cs`, `DatenschutzAnsicht.axaml`

Windows liefert den Zustand ohne Adminrechte über die Shell-Eigenschaft `System.Volume.BitLockerProtection`. Sie ist nicht dokumentiert. Die Werte stammen aus einer [Messung auf Windows 10](https://stackoverflow.com/a/47192128): 1 ein, 2 aus, 3 wird verschlüsselt, 4 wird entschlüsselt, 5 angehalten, 8 wartet auf Aktivierung. Nur 1 gilt als geschützt: Bei 5 und 8 ist der Schutz laut derselben Tabelle ausgeschaltet. Alles andere heisst «unbekannt».

- [ ] Tests für jeden Zustand
- [ ] Umsetzen, Commit
- [ ] Offen: auf dem Laptop mit der Anzeige von Windows vergleichen

## Aufgabe 7: Abschluss

- [ ] `docs/oberflaeche.md`, `docs/installation.md` und `docs/sicherung-format.md` nachführen
- [ ] Bilder aller Seiten in zwei Fenstergrössen ansehen
- [ ] etappe-1 holen, alle Tests, Übergabe an den Bau des Setups
