using CommunityToolkit.Mvvm.Input;
using WrAssistent.Daten;

namespace WrAssistent.App.AnsichtModelle;

/// <summary>Eine Anlage in einer Gruppe, mit dem Feld zum Zuordnen.</summary>
public sealed record Gruppenzeile(Anlagenzeile Zeile, Zuordnung Zuordnung, bool OhneKunde);

/// <summary>Ein Kunde auf der Startseite mit den Anlagen, die Suche und Filter übrig lassen.</summary>
/// <param name="Zeile">Adresse und wie viele Anlagen der Kunde insgesamt hat.</param>
public sealed record Kundengruppe(string Name, string Zeile, bool OhneKunde, IReadOnlyList<Gruppenzeile> Anlagen,
    IRelayCommand? Oeffne)
{
    public bool HatKunde => !OhneKunde;

    public bool HatAnlagen => Anlagen.Count > 0;

    public string OeffnenName => $"Kunde {Name} öffnen";

    public static string Anzahl(int anlagen) => anlagen switch
    {
        0 => "Keine Anlage",
        1 => "1 Anlage",
        _ => $"{anlagen} Anlagen",
    };
}
