using Microsoft.Data.Sqlite;
using WrAssistent.Daten;
using WrAssistent.Deye;

namespace WrAssistent.App.AnsichtModelle;

/// <summary>Die Seite, wenn die App nicht starten kann.</summary>
public sealed record StartfehlerModell(string Titel, string Text, string Einzelheiten)
{
    /// <summary>Nur bei beschädigten Daten: Sonst sind sie noch heil, und ein Backup würde sie ersetzen.</summary>
    public RettungModell? Rettung { get; init; }

    public static StartfehlerModell Aus(Exception e, string pfad, TimeProvider? uhr = null)
    {
        var (titel, text) = e switch
        {
            DatenbankZuNeu => ("Diese App ist zu alt für deine Daten",
                "Die Daten stammen aus einer neueren Version. Installiere die neuste Version der App. " +
                "Deine Daten wurden nicht verändert."),
            _ when DatenbankUnlesbar.Trifft(e) => ("Die Daten lassen sich nicht lesen",
                "Die Datei ist beschädigt oder gehört nicht zu dieser App. Die App hat nichts verändert. " +
                "Hast du ein Backup, stelle es wieder her. Lösche die Datei nicht, vielleicht lassen sich Daten daraus retten."),
            UmstellungFehler u => ("Deine Daten sind noch im alten Stand",
                "Die neue Version konnte sie nicht umstellen. Deine Daten sind unverändert. Meist fehlt Platz: Mach auf der " +
                "Festplatte etwas frei und versuche es noch einmal. Hilft das nicht, installiere wieder die vorherige Version." +
                (u.Kopie is { } kopie ? $" Eine Kopie von vorher liegt in «{kopie}»." : "")),
            DatenbankOhneWal => ("Die Daten liegen am falschen Ort",
                "Der Ordner mit den Daten muss auf einem lokalen Laufwerk liegen, nicht auf einem Netzlaufwerk."),
            WiederherstellungFehler => ("Das Wiederherstellen ist noch nicht abgeschlossen", e.Message),
            RegelFehler => ("Die Regeln lassen sich nicht laden",
                "Ohne geprüfte Regeln zeigt die App keine Sollwerte. Installiere die App neu. " +
                "Deine Anlagen bleiben dabei erhalten."),
            // SQLite: Lese- oder Schreibfehler (10) und volle Festplatte (13).
            SqliteException { SqliteErrorCode: 10 or 13 } => ("Die Daten lassen sich gerade nicht öffnen",
                "Meist fehlt Platz: Mach auf der Festplatte etwas frei und versuche es noch einmal. " +
                "Lösche die Datei mit den Daten nicht."),
            UnauthorizedAccessException => ("Kein Zugriff auf die Daten",
                "Die App darf den Ordner mit den Daten nicht lesen oder schreiben. " +
                "Prüfe die Berechtigungen des Ordners."),
            _ => ("Die App kann nicht starten",
                "Beim Öffnen der Daten ist ein Fehler aufgetreten. Schliesse andere Programme, die auf den " +
                "Ordner zugreifen, und versuche es noch einmal."),
        };
        return new StartfehlerModell(titel, text, $"Datei: {pfad}\n{e.Message}")
        {
            Rettung = DatenbankUnlesbar.Trifft(e)
                ? new RettungModell(Path.GetDirectoryName(Path.GetFullPath(pfad))!, uhr ?? TimeProvider.System)
                : null,
        };
    }
}
