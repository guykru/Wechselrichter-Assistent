using System.Globalization;
using MigraDoc.DocumentObjectModel;
using MigraDoc.DocumentObjectModel.Tables;
using static WrAssistent.Protokoll.Berichtsbau;

namespace WrAssistent.Protokoll;

// Setzt den Bericht einer Jahreskontrolle zusammen.
internal sealed class Kontrollbericht(KontrollDaten daten)
{
    private const string Titel = "Kontrollbericht";

    private readonly Document _dokument = new();
    private Section _seite = null!;

    private string Datum => daten.Erstellt.ToString("dd.MM.yyyy", CultureInfo.InvariantCulture);

    public Document Baue()
    {
        _seite = _dokument.AddSection();
        _dokument.Info.Title = $"{Titel} {Sauber(daten.Anlage.Name).Replace("\u00AD", "")}";
        Richte(_dokument, _seite, $"{Titel} vom {Datum}");
        Firmenkopf(_seite, daten.Firma);
        Kopf();
        Ergebnis();
        Aenderungen();
        Einstellungen();
        Zustand();
        Zaehler();
        Punkte();
        Schluss();
        return _dokument;
    }

    private void Kopf()
    {
        var titel = Absatz(_seite.AddParagraph(), Titel);
        titel.Format.Font.Size = 22;
        titel.Format.Font.Bold = true;
        titel.Format.Font.Color = Blau;

        var anlage = daten.Anlage;
        var name = Absatz(_seite.AddParagraph(), anlage.Name);
        name.Format.Font.Size = 13;
        name.Format.Font.Bold = true;
        name.Format.SpaceAfter = Unit.FromPoint(8);

        static string Oder(string text) => string.IsNullOrWhiteSpace(text) ? "nicht erfasst" : text;
        Angaben(
        [
            ("Kunde", string.IsNullOrWhiteSpace(daten.Kunde) ? "noch ohne Kunde" : daten.Kunde),
            ("Ort", Oder(anlage.Ort)),
            ("Kontrolle", $"{Datum}, {daten.Erstellt.ToString("HH:mm", CultureInfo.InvariantCulture)}"),
            ("Modell", daten.Modell?.Name ?? "unbekannt"),
            ("Seriennummer", Oder(anlage.Seriennummer)),
            ("Firmware", Oder(anlage.Firmware)),
            ("Batterie", $"{daten.Batterie?.Name ?? "unbekannt"}, Anzahl Module: {anlage.Eckdaten.Module}"),
        ]);
    }

    private void Ergebnis()
    {
        Ueberschrift("Ergebnis");
        var tabelle = _seite.AddTable();
        tabelle.AddColumn(Unit.FromCentimeter(Breite));
        var zelle = tabelle.AddRow().Cells[0];
        zelle.Shading.Color = Flaeche;
        tabelle.TopPadding = tabelle.BottomPadding = Unit.FromPoint(6);
        tabelle.LeftPadding = tabelle.RightPadding = Unit.FromPoint(8);
        var ergebnis = Absatz(zelle.AddParagraph(), daten.Ergebnis);
        ergebnis.Format.Font.Size = 13;
        ergebnis.Format.Font.Bold = true;
        if (!string.IsNullOrWhiteSpace(daten.Bemerkung))
            Absatz(zelle.AddParagraph(), daten.Bemerkung.Trim()).Format.SpaceBefore = Unit.FromPoint(3);
    }

    private void Aenderungen()
    {
        Ueberschrift("Was hat sich geändert?");
        Absatz(_seite.AddParagraph(), daten.Vergleich).Format.SpaceAfter = Unit.FromPoint(4);
        if (daten.Aenderungen.Count == 0)
        {
            Absatz(_seite.AddParagraph(), "Keine Einstellung ist anders als beim früheren Stand.");
            return;
        }

        Tabelle([6.2, 3.3, 3.3, 4.6], ["Einstellung", "Früher", "Heute", "Beurteilung"],
            daten.Aenderungen.Select(a => new[]
            {
                a.Name, a.Frueher, a.Heute, a.Entscheid switch
                {
                    Aenderungsentscheid.Gewollt => "so gewollt",
                    Aenderungsentscheid.Zurueckgestellt => "am Display zurückzustellen",
                    Aenderungsentscheid.Kenntnis => "zur Kenntnis",
                    _ => "nicht beurteilt",
                },
            }));
    }

    private void Einstellungen()
    {
        if (daten.Einstellungen.Count == 0)
            return;

        Ueberschrift("Einstellungen");
        Tabelle([8.4, 4.2, 4.8], ["Einstellung", "Heute", "Ergebnis"], daten.Einstellungen.Select(z => new[]
        {
            z.Name, z.Heute, z.Ergebnis switch
            {
                Zeilenergebnis.Gleich => "gleich",
                Zeilenergebnis.Geaendert => "geändert",
                Zeilenergebnis.OhneFrueheren => "kein früherer Wert",
                _ => "am Display ansehen",
            },
        }));
    }

    private void Zustand()
    {
        Ueberschrift("Meldungen");
        Absatz(_seite.AddParagraph(), daten.Meldungstitel);
        foreach (var meldung in daten.Meldungen)
        {
            var absatz = Absatz(_seite.AddParagraph(), "• " + meldung);
            absatz.Format.LeftIndent = Unit.FromCentimeter(0.35);
            absatz.Format.FirstLineIndent = Unit.FromCentimeter(-0.3);
        }

        foreach (var gruppe in daten.Gruppen.Where(g => g.Zeilen.Count > 0))
        {
            Ueberschrift(gruppe.Titel);
            Angaben(gruppe.Zeilen.Select(z => (z.Name, z.Wert)));
        }
    }

    private void Zaehler()
    {
        if (daten.Zaehler.Count == 0)
            return;

        Ueberschrift("Zähler");
        if (daten.Zaehler.Any(z => z.Frueher.Length > 0))
            Tabelle([5.4, 4, 4, 4], ["Zähler", "Früher", "Heute", "Seither"],
                daten.Zaehler.Select(z => new[] { z.Name, z.Frueher, z.Heute, z.Seither }), rechtsAb: 1);
        else
            Tabelle([5.4, 4], ["Zähler", "Heute"], daten.Zaehler.Select(z => new[] { z.Name, z.Heute }), rechtsAb: 1);
    }

    private void Punkte()
    {
        if (daten.Punkte.Count == 0)
            return;

        Ueberschrift("Am Gerät angesehen");
        Tabelle([13, 4.4], ["Punkt", "Ergebnis"],
            daten.Punkte.Select(p => new[] { p.Text, p.Abgehakt ? "angesehen" : "nicht angesehen" }));
    }

    private void Schluss()
    {
        if (daten.NaechsteKontrolle is { } tag)
        {
            var naechste = Absatz(_seite.AddParagraph(),
                $"Nächste Kontrolle {tag.ToString("dd.MM.yyyy", CultureInfo.InvariantCulture)}");
            naechste.Format.SpaceBefore = Unit.FromPoint(14);
            naechste.Format.Font.Bold = true;
        }

        var hinweis = Absatz(_seite.AddParagraph(), "Die App hat das Gerät nur gelesen und nichts daran geändert.");
        hinweis.Format.SpaceBefore = Unit.FromPoint(daten.NaechsteKontrolle is null ? 14 : 4);
        hinweis.Format.Font.Color = Grau;
    }

    private void Ueberschrift(string text) => _seite.AddParagraph(text, StyleNames.Heading1);

    private void Angaben(IEnumerable<(string Was, string Wert)> angaben)
    {
        var tabelle = _seite.AddTable();
        tabelle.LeftPadding = 0;
        tabelle.AddColumn(Unit.FromCentimeter(4.3));
        tabelle.AddColumn(Unit.FromCentimeter(Breite - 4.3));
        foreach (var (was, wert) in angaben)
        {
            var zeile = tabelle.AddRow();
            zeile.BottomPadding = Unit.FromPoint(1);
            Absatz(zeile.Cells[0].AddParagraph(), was).Format.Font.Color = Grau;
            Absatz(zeile.Cells[1].AddParagraph(), wert);
        }
    }

    /// <param name="rechtsAb">Ab dieser Spalte stehen Zahlen, rechtsbündig.</param>
    private void Tabelle(double[] breiten, string[] kopf, IEnumerable<string[]> zeilen, int rechtsAb = int.MaxValue)
    {
        var tabelle = _seite.AddTable();
        tabelle.LeftPadding = 0;
        tabelle.TopPadding = tabelle.BottomPadding = Unit.FromPoint(2.5);
        foreach (var breite in breiten)
            tabelle.AddColumn(Unit.FromCentimeter(breite));

        var oben = tabelle.AddRow();
        oben.HeadingFormat = true;
        oben.Borders.Bottom.Width = 0.75;
        oben.Borders.Bottom.Color = Grau;
        Fuelle(oben, kopf, kopfzeile: true);
        foreach (var werte in zeilen)
        {
            var zeile = tabelle.AddRow();
            zeile.Borders.Bottom.Width = 0.5;
            zeile.Borders.Bottom.Color = Linie;
            Fuelle(zeile, werte, kopfzeile: false);
        }

        void Fuelle(Row zeile, string[] werte, bool kopfzeile)
        {
            for (var i = 0; i < werte.Length; i++)
            {
                var absatz = Absatz(zeile.Cells[i].AddParagraph(), werte[i]);
                if (i >= rechtsAb)
                    absatz.Format.Alignment = ParagraphAlignment.Right;
                if (kopfzeile)
                {
                    absatz.Format.Font.Size = 8;
                    absatz.Format.Font.Color = Grau;
                    absatz.Format.Font.Bold = true;
                }
                else if (i == 0)
                {
                    absatz.Format.Font.Bold = true;
                }
            }
        }
    }
}
