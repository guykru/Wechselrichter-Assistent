using System.Globalization;
using CommunityToolkit.Mvvm.Input;
using WrAssistent.Daten;

namespace WrAssistent.App.Schreiben;

/// <summary>Eine Einstellung, die sich einzeln schreiben lässt oder sagt, warum nicht.</summary>
/// <param name="Ort">Menü und Seite am Gerät.</param>
/// <param name="Grund">Warum gesperrt, sonst leer.</param>
public sealed record Schreibzeile(string SollwertId, string Feld, string Ort, string Jetzt, string Neu, string Quelle,
    string Grund, bool Stimmt, bool KannSchreiben, IRelayCommand Schreibe)
{
    /// <summary>Wie weit der Schreibtest hier ist, leer solange nichts geprüft ist.</summary>
    public string Teststand { get; init; } = "";

    public bool HatTeststand => Teststand.Length > 0;

    public bool HatQuelle => Quelle.Length > 0;

    public bool HatGrund => Grund.Length > 0;

    public bool IstGesperrt => !Stimmt && !KannSchreiben;

    public string KnopfName => $"{Ort}, {Feld} auf {Neu} schreiben";
}

/// <summary>Eine frühere Änderung an diesem Gerät.</summary>
/// <param name="Zurueck">Schreibt den alten Wert zurück, null wenn das jetzt nicht geht.</param>
public sealed record Aenderungszeile(string Titel, string Text, string Ergebnis, bool IstGut, IRelayCommand? Zurueck)
{
    public bool KannZurueck => Zurueck is not null;

    public string ZurueckName => $"{Titel}: alten Wert zurückschreiben";

    public static Aenderungszeile Aus(Aenderung a, IRelayCommand? zurueck, bool laeuft = false) => new(
        a.Bezeichnung + (a.MachtRueckgaengig is null ? ""
            : a.Stand == Schreibstand.Bestaetigt ? ", alter Wert zurückgeschrieben" : ", alten Wert zurückschreiben"),
        $"{a.Begonnen.ToString("dd.MM.yyyy, HH:mm", CultureInfo.InvariantCulture)}, von {a.VorherText} auf {a.NachherText}. "
            + Rohwerte.Text(a.Start, ("vorher", a.Vorher), ("neu", a.Nachher), ("gelesen", a.Gelesen)),
        string.Join(" ", new[] { laeuft ? "Läuft noch." : Name(a), a.Hinweis }.Where(t => t.Length > 0)),
        a.Stand == Schreibstand.Bestaetigt, zurueck);

    private static string Name(Aenderung a) => a.Stand switch
    {
        Schreibstand.Bestaetigt => "Geschrieben und zurückgelesen.",
        Schreibstand.NichtUebernommen when a.Gelesen is null => "Nicht geschrieben.",
        Schreibstand.NichtUebernommen => $"Nicht übernommen, gelesen: {a.GelesenText}.",
        Schreibstand.Abgelehnt => "Vom Gerät abgelehnt, nichts geändert.",
        _ => "Ergebnis unbekannt.",
    };
}
