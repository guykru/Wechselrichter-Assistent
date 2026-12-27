using System.Globalization;
using CommunityToolkit.Mvvm.Input;
using WrAssistent.Daten;
using WrAssistent.Protokoll;

namespace WrAssistent.App.AnsichtModelle;

/// <summary>Ein Foto im Verlauf mit dem Schritt, zu dem es gehört.</summary>
public sealed record Verlaufsfoto(string Name, Fotokachel Kachel);

/// <summary>Ein Eintrag im Verlauf eines Kunden. Fotos vom selben Tag und derselben Anlage stehen beisammen.</summary>
/// <param name="Zeit">Null bei Fotos aus einer Version, die das Datum noch nicht notierte.</param>
public sealed record Verlaufszeile(DateTimeOffset? Zeit, string Titel, string Anlage, string Text)
{
    public string Datum => Zeit?.ToString("dd.MM.yyyy", CultureInfo.InvariantCulture) ?? "Ohne Datum";

    public IAsyncRelayCommand? OeffnePdf { get; init; }

    public IRelayCommand? Loesche { get; init; }

    public IReadOnlyList<Verlaufsfoto> Fotos { get; init; } = [];

    public bool HatText => Text.Length > 0;

    public bool HatPdf => OeffnePdf is not null;

    public bool HatFotos => Fotos.Count > 0;

    public bool LaesstSichLoeschen => Loesche is not null;

    public string AnlageText => Anlage.Length > 0 ? $", {Anlage}" : "";

    public string LoeschenName => $"{Titel} vom {Datum} löschen";

    public string PdfName => $"{Titel} vom {Datum} öffnen";

    public static string Name(Verlaufsart art) => art switch
    {
        Verlaufsart.Einstellprotokoll => "Einstellprotokoll",
        Verlaufsart.Pruefbericht => "Prüfbericht",
        Verlaufsart.Kontrollbericht => "Kontrollbericht",
        _ => "Besuch",
    };

    /// <summary>Der ganze Verlauf eines Kunden, das Neuste zuerst.</summary>
    public static IReadOnlyList<Verlaufszeile> Baue(Dienste dienste, Guid kundeId, IReadOnlyList<Anlagenzeile> anlagen,
        Func<Verlaufseintrag, Task> oeffnePdf, Action<Verlaufseintrag> loesche, Action<Erinnerung> loescheErinnerung)
    {
        var namen = anlagen.ToDictionary(z => z.Anlage.Id, z => z.Name);
        var zeilen = dienste.Verlauf.Kunde(kundeId).Select(e => new Verlaufszeile(e.Zeit, Name(e.Art), e.AnlageId is { } id ? namen.GetValueOrDefault(id, "") : "", e.Text)
            {
                OeffnePdf = e.Art == Verlaufsart.Besuch ? null : new AsyncRelayCommand(() => oeffnePdf(e)),
                Loesche = new RelayCommand(() => loesche(e)),
            }).ToList();
        // Offene Erinnerungen stehen bei den Erinnerungen, in den Verlauf kommt nur, was erledigt ist.
        zeilen.AddRange(dienste.Erinnerungen.Kunde(kundeId).Where(e => e.Erledigt is not null).Select(e =>
            new Verlaufszeile(e.Erledigt, "Erinnerung erledigt", "", e.Text)
            {
                Loesche = new RelayCommand(() => loescheErinnerung(e)),
            }));
        foreach (var anlage in anlagen)
        {
            if (anlage is { ZeigtFortschritt: true, Fortschritt.Begonnen: true }
                && dienste.Anlagen.Istwerte(anlage.Anlage.Id) is { Count: > 0 } ist)
            {
                zeilen.Add(new Verlaufszeile(ist.Max(i => i.Zeit),
                    anlage.Fortschritt.Fertig ? "Einrichtung fertig" : "Einrichtung läuft", anlage.Name,
                    anlage.Fortschritt.Fertig ? "" : anlage.Fortschritt.Text));
            }

            zeilen.AddRange(Fotozeilen(dienste, anlage));
        }

        return [.. zeilen.OrderByDescending(z => z.Zeit ?? DateTimeOffset.MinValue)];
    }

    private static IEnumerable<Verlaufszeile> Fotozeilen(Dienste dienste, Anlagenzeile anlage)
    {
        var schritte = Auswahl.Schritte(dienste.Modul, anlage.Anlage.Eckdaten).ToDictionary(s => s.Id, s => s.Titel);
        return dienste.Fotos.Fotos(anlage.Anlage.Id).GroupBy(f => f.Zeit?.Date).Select(g =>
            new Verlaufszeile(g.Max(f => f.Zeit), g.Count() == 1 ? "1 Foto" : $"{g.Count()} Fotos", anlage.Name, "")
            {
                Fotos = [.. g.Select(f => new Verlaufsfoto(
                    Typenschild.Name(f.SchrittId) ?? schritte.GetValueOrDefault(f.SchrittId, "Früherer Schritt"),
                    new Fotokachel(f, _ => { })))],
            });
    }
}
