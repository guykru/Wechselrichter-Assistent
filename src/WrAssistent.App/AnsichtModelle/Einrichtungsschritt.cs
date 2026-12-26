using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using WrAssistent.Daten;
using WrAssistent.Kern;

namespace WrAssistent.App.AnsichtModelle;

/// <summary>Alles, was zu einem Schritt auf dem Bildschirm steht.</summary>
public sealed partial class Einrichtungsschritt : ObservableObject
{
    // Hinweise der Regeln, die genau zu einem Feld gehören. Die übrigen stehen bei den Eckdaten.
    private static readonly Dictionary<string, string> HinweisZuFeld = new()
    {
        ["NETZSIGNAL_OHNE_GENERATOR"] = "netzsignal",
        ["STROM_UEBER_EMPFEHLUNG"] = "batterie.ladestrom",
    };

    private readonly Schritt _schritt;

    /// <param name="geaendert">Wann die Anlage zuletzt geändert wurde.</param>
    public Einrichtungsschritt(Schritt schritt, int anzahl, Sollwertsatz satz, IReadOnlyList<Istwert> istwerte,
        IReadOnlyList<Entscheidung> entscheidungen, int hoechstensA, bool erledigt, bool nachpruefen,
        DateTimeOffset geaendert, IReadOnlyDictionary<string, Vorgabe> vorgaben, Fotoliste fotos)
    {
        _schritt = schritt;
        Nachpruefen = nachpruefen;
        Fotos = fotos;
        var ist = istwerte.ToDictionary(i => i.SollwertId);
        Felder = [.. schritt.Felder.Select(f => new Feldeingabe(f, satz.Werte.FirstOrDefault(w => w.Id == f.SollwertId),
            ist.GetValueOrDefault(f.SollwertId), entscheidungen.FirstOrDefault(e => e.SollwertId == f.SollwertId),
            hoechstensA, IstVeraltet(ist.GetValueOrDefault(f.SollwertId)), vorgaben.GetValueOrDefault(f.SollwertId)))];
        OffeneFelder = [.. Felder.Where(f => f.IstOffen)];

        Kopf = $"Schritt {schritt.Nr} von {anzahl}";
        if (erledigt)
        {
            var zeiten = Felder.Where(f => ist.ContainsKey(f.Id)).Select(f => ist[f.Id].Zeit).ToList();
            Kopf += zeiten.Count == 0 ? ", erledigt"
                : ", erledigt am " + zeiten.Max().ToLocalTime().ToString("dd.MM.yyyy, HH:mm", CultureInfo.InvariantCulture);
        }

        // Einen offenen Wert kann man schon bei den Eckdaten eintippen. Solange der Schritt nicht bestätigt ist,
        // merkt sich niemand, für welche Eckdaten er galt. Vom Gerät gelesen stimmt er auch danach noch.
        bool IstVeraltet(Istwert? wert) => nachpruefen
            || (!erledigt && wert is { Herkunft: Herkunft.Abgetippt } && wert.Zeit < geaendert);

        // Ohne Wert gibt es auch keine Quelle dazu.
        var quelle = Sollwerttabelle.Quellen(Felder.Select(f => f.Soll).OfType<Sollwert>().Where(s => s.Wert is not null));
        Quelle = quelle.Length == 0 ? "" : $"Quelle: {quelle}";
        Hinweise = [.. satz.Hinweise.Where(h => HinweisZuFeld.TryGetValue(h.Code, out var feld)
            && Felder.Any(f => f.Id == feld)).Select(h => h.Text)];
    }

    public string Id => _schritt.Id;

    public string Kopf { get; }

    public string Titel => _schritt.Titel;

    public string Menue => _schritt.Menue == _schritt.Seite ? _schritt.Menue : $"{_schritt.Menue} › {_schritt.Seite}";

    public bool MenueOffen => _schritt.MenueStatus == RegelStatus.Offen;

    public string Grund => _schritt.Grund;

    public bool Sicherheitsrelevant => _schritt.Sicherheitsrelevant;

    public string Quelle { get; }

    public IReadOnlyList<string> Hinweise { get; }

    public IReadOnlyList<Feldeingabe> Felder { get; }

    public IReadOnlyList<Feldeingabe> OffeneFelder { get; }

    public bool HatOffene => OffeneFelder.Count > 0;

    public string OffeneFrage => !OffeneFelder.Any(f => Vorgabewerte.Passt(f.Soll))
            ? (OffeneFelder.Count == 1 ? "Dieser Sollwert ist" : "Diese Sollwerte sind") + " noch offen. Was hast du eingestellt?"
        : OffeneFelder.Count == 1
            ? "Welchen Wert stellst du ein? Für diese Kombination hat die App keinen bestätigten Wert aus der Anleitung."
        : "Welche Werte stellst du ein? Für diese Kombination hat die App keine bestätigten Werte aus der Anleitung.";

    /// <summary>Kündigt an, dass die App sich die Werte merkt.</summary>
    public bool MerktWerte => OffeneFelder.Any(f => Vorgabewerte.Passt(f.Soll));

    /// <summary>Bestätigt, aber seither haben sich die Sollwerte geändert.</summary>
    public bool Nachpruefen { get; }

    public Fotoliste Fotos { get; }

    /// <summary>Warum «Eingestellt» nicht weitergeführt hat.</summary>
    [ObservableProperty]
    public partial string? Fehler { get; set; }

    [ObservableProperty]
    public partial string WeiterText { get; set; } = "";

    public bool HatUngespeichertes => Felder.Any(f => f.HatUngespeichertes);

    /// <summary>Prüft alle Felder, damit alle Meldungen auf einmal dastehen.</summary>
    public bool Pruefe() => Felder.Count(f => !f.Pruefe()) == 0;
}
