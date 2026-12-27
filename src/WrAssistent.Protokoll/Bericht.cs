using System.Globalization;
using System.Text;
using MigraDoc.DocumentObjectModel;
using MigraDoc.DocumentObjectModel.Tables;
using SkiaSharp;
using WrAssistent.Daten;
using WrAssistent.Kern;
using WrAssistent.Protokoll.Schrift;

namespace WrAssistent.Protokoll;

// Setzt aus den Daten das Dokument zusammen, ein Objekt je Bericht.
internal sealed class Bericht
{
    private const string Betriebsstrom = "netzladung.strom.betrieb";
    private const string Inbetriebnahmestrom = "netzladung.strom.inbetriebnahme";
    private const string Abweichung = "ABWEICHUNG";
    private const string Nochmals = "nochmals prüfen";
    private const string Solarleistung = "solar.max";
    private const char Geschuetzt = '\u00A0';

    private static readonly Color Blau = new(36, 64, 214);
    private static readonly Color Grau = new(74, 84, 120);
    private static readonly Color Linie = new(188, 196, 218);
    private static readonly Color Flaeche = new(237, 240, 248);
    private static readonly Color Warnflaeche = new(255, 228, 214);

    // Nutzbare Breite auf A4 und die Spalten der Wertetabelle in Zentimetern.
    private const double Breite = 17.4;
    private static readonly double[] Spalten = [4.1, 4.0, 4.1, 2.4, 2.8];

    private readonly ProtokollDaten _daten;
    private readonly Document _dokument = new();
    private readonly Section _seite;
    private readonly Dictionary<string, Sollwert> _soll;
    private readonly Dictionary<string, Istwert> _ist;
    private readonly Dictionary<string, Entscheidung> _entscheidungen;
    private readonly Dictionary<string, Vorschlag> _vorschlaege;
    private readonly HashSet<string> _nichtGeprueft;
    private readonly IReadOnlyList<(Foto Foto, Fotobild Bild)> _fotos;

    public Bericht(ProtokollDaten daten)
    {
        _daten = daten = Bereinigt(daten);
        _soll = daten.Soll.Werte.ToDictionary(w => w.Id, StringComparer.Ordinal);
        _ist = daten.Ist.ToDictionary(w => w.SollwertId, StringComparer.Ordinal);
        _entscheidungen = daten.Entscheidungen.ToDictionary(e => e.SollwertId, StringComparer.Ordinal);
        _vorschlaege = daten.Vorschlaege.ToDictionary(v => v.SollwertId, StringComparer.Ordinal);
        _nichtGeprueft = daten.NichtGeprueft.ToHashSet(StringComparer.Ordinal);

        var pfade = daten.FotoDateien.ToDictionary(d => d.FotoId, d => d.Pfad);
        _fotos = [.. daten.Fotos
            .OrderBy(f => f.SchrittId == Typenschild.Wechselrichter ? -2
                : f.SchrittId == Typenschild.Batterie ? -1
                : SchrittZu(f.SchrittId)?.Schritt.Nr ?? int.MaxValue)
            .Select(f => (f, Fotobild.Lade(f, pfade.GetValueOrDefault(f.Id))))];

        _seite = _dokument.AddSection();
    }

    // Was nicht in den Bericht gehört, fällt hier weg, so zeigt es kein Abschnitt.
    private static ProtokollDaten Bereinigt(ProtokollDaten d)
    {
        // Ohne Solarleistung ist die 0 kein Sollwert, sondern eine fehlende Angabe.
        if (d.Anlage.Eckdaten.Wp == 0)
            d = d with
            {
                Soll = d.Soll with
                {
                    Werte = [.. d.Soll.Werte.Select(w =>
                        w.Id == Solarleistung ? w with { Wert = null, Status = RegelStatus.Offen } : w)],
                },
            };

        // An einer bestehenden Anlage gibt es den Strom der Inbetriebnahme nicht.
        if (d.Art == Berichtsart.Pruefung)
            d = d with
            {
                Soll = d.Soll with { Werte = [.. d.Soll.Werte.Where(w => w.Id != Inbetriebnahmestrom)] },
                Ist = [.. d.Ist.Where(w => w.SollwertId != Inbetriebnahmestrom)],
                Entscheidungen = [.. d.Entscheidungen.Where(e => e.SollwertId != Inbetriebnahmestrom)],
                Vorschlaege = [.. d.Vorschlaege.Where(v => v.SollwertId != Inbetriebnahmestrom)],
                NichtGeprueft = [.. d.NichtGeprueft.Where(id => id != Inbetriebnahmestrom)],
            };

        // OrderBy ist stabil: Innerhalb einer Stufe bleibt die übergebene Reihenfolge.
        return d with { Vorschlaege = [.. d.Vorschlaege.OrderBy(v => v.Stufe)] };
    }

    private string Titel => _daten.Art == Berichtsart.Pruefung ? "Prüfbericht" : "Einstellprotokoll";

    private string Datum => _daten.Erstellt.ToString("dd.MM.yyyy", CultureInfo.InvariantCulture);

    public Document Baue()
    {
        Vorbereiten();
        Firmenkopf();
        Kopf();
        OffenePunkte();
        Werte();
        if (_daten.Art == Berichtsart.Pruefung)
            Pruefvorschlaege();
        else
            Abgelehnte();
        Aenderungen();
        Bemerkung();
        Fotos();
        return _dokument;
    }

    private void Vorbereiten()
    {
        _dokument.Info.Title = $"{Titel} {Sauber(_daten.Anlage.Name).Replace("\u00AD", "")}";
        _dokument.Info.Author = "";

        var normal = _dokument.Styles[StyleNames.Normal]!;
        normal.Font.Name = NotoSchrift.Familie;
        normal.Font.Size = 9.5;
        var ueberschrift = _dokument.Styles[StyleNames.Heading1]!;
        ueberschrift.Font.Size = 12.5;
        ueberschrift.Font.Bold = true;
        ueberschrift.Font.Color = Blau;
        ueberschrift.ParagraphFormat.SpaceBefore = Unit.FromPoint(14);
        ueberschrift.ParagraphFormat.SpaceAfter = Unit.FromPoint(6);
        ueberschrift.ParagraphFormat.KeepWithNext = true;

        var layout = _seite.PageSetup;
        layout.PageFormat = PageFormat.A4;
        layout.PageWidth = Unit.FromCentimeter(21);
        layout.PageHeight = Unit.FromCentimeter(29.7);
        layout.LeftMargin = layout.RightMargin = Unit.FromCentimeter(1.8);
        layout.TopMargin = Unit.FromCentimeter(1.6);
        layout.BottomMargin = Unit.FromCentimeter(2);
        layout.FooterDistance = Unit.FromCentimeter(0.8);

        var fuss = _seite.Footers.Primary.AddParagraph();
        fuss.Format.Alignment = ParagraphAlignment.Right;
        fuss.Format.Font.Size = 8;
        fuss.Format.Font.Color = Grau;
        fuss.AddText($"{Titel} vom {Datum}  ·  Regelversion {Sauber(_daten.Soll.Regelversion)}  ·  Seite ");
        fuss.AddPageField();
        fuss.AddText(" von ");
        fuss.AddNumPagesField();
    }

    // Links die Angaben, rechts das Logo, darunter eine Linie. Ohne Angaben beginnt die Seite mit dem Titel.
    private void Firmenkopf()
    {
        const double logobreite = 5.5, logohoehe = 2.2, cmJePixel = 2.54 / 150;
        var firma = _daten.Firma;
        var masse = firma.Logo is { } daten ? SKBitmap.DecodeBounds(daten) : SKImageInfo.Empty;
        var hatLogo = masse is { Width: > 0, Height: > 0 };
        string[] zeilen = [.. new[] { firma.Name, firma.Adresse, firma.Telefon }
            .Select(z => z.Trim()).Where(z => z.Length > 0)];
        if (zeilen.Length == 0 && !hatLogo)
            return;

        var tabelle = _seite.AddTable();
        tabelle.LeftPadding = tabelle.RightPadding = 0;
        tabelle.AddColumn(Unit.FromCentimeter(Breite - logobreite - 0.4));
        tabelle.AddColumn(Unit.FromCentimeter(logobreite + 0.4));
        var zeile = tabelle.AddRow();
        zeile.BottomPadding = Unit.FromPoint(8);
        zeile.Borders.Bottom.Width = 0.75;
        zeile.Borders.Bottom.Color = Linie;
        foreach (var text in zeilen)
        {
            var absatz = Absatz(zeile.Cells[0].AddParagraph(), text);
            if (text == firma.Name.Trim())
            {
                absatz.Format.Font.Bold = true;
                absatz.Format.Font.Size = 11;
            }
        }

        if (hatLogo)
        {
            var absatz = zeile.Cells[1].AddParagraph();
            absatz.Format.Alignment = ParagraphAlignment.Right;
            var bild = absatz.AddImage("base64:" + Convert.ToBase64String(firma.Logo!));
            bild.LockAspectRatio = true;
            // Ein kleines Bild bleibt klein, vergrössert wäre es unscharf.
            bild.Width = Unit.FromCentimeter(masse.Width * Math.Min(cmJePixel,
                Math.Min(logobreite / masse.Width, logohoehe / masse.Height)));
        }

        _seite.AddParagraph().Format.SpaceAfter = Unit.FromPoint(2);
    }

    private void Kopf()
    {
        var titel = Absatz(_seite.AddParagraph(), Titel);
        titel.Format.Font.Size = 22;
        titel.Format.Font.Bold = true;
        titel.Format.Font.Color = Blau;

        var anlage = _daten.Anlage;
        var name = Absatz(_seite.AddParagraph(), anlage.Name);
        name.Format.Font.Size = 13;
        name.Format.Font.Bold = true;
        name.Format.SpaceAfter = Unit.FromPoint(8);

        static string Oder(string text) => string.IsNullOrWhiteSpace(text) ? "nicht erfasst" : text;
        static string JaNein(bool wert) => wert ? "ja" : "nein";
        var eck = anlage.Eckdaten;
        (string, string)[] angaben =
        [
            ("Ort", Oder(anlage.Ort)),
            ("Anlage", anlage.Art == Anlagenart.Neu ? "neu eingerichtet" : "bestehend"),
            ("Erstellt", $"{Datum}, {_daten.Erstellt.ToString("HH:mm", CultureInfo.InvariantCulture)}"),
            ("Modell", _daten.Modell?.Name ?? "unbekannt"),
            ("Gerätetyp", Oder(anlage.Geraetetyp)),
            ("Seriennummer", Oder(anlage.Seriennummer)),
            ("Firmware", Oder(anlage.Firmware)),
            ("Batterie", $"{_daten.Batterie?.Name ?? "unbekannt"}, Anzahl Module: {eck.Module}"),
            ("Batterie, Typenschild", Oder(anlage.Batterietyp)),
            ("Solarleistung", eck.Wp == 0 ? "nicht erfasst" : $"{eck.Wp} Wp"),
            ("Cosinus phi", eck.CosPhi?.ToString("0.00", CultureInfo.InvariantCulture) ?? "nicht erfasst"),
            ("Weiterer Wechselrichter", JaNein(eck.WeitererWechselrichter)),
            ("Generator", JaNein(eck.Generator)),
            ("Regeln", $"Regelversion {_daten.Soll.Regelversion}"),
        ];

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

    private void OffenePunkte()
    {
        Ueberschrift("Offene Punkte und Hinweise");
        var punkte = new List<string>();

        punkte.AddRange(_daten.Schritte.Where(OhneFoto)
            .Select(s => $"Foto fehlt: {Schrittname(s.Schritt)} (sicherheitsrelevant)"));

        if (_daten.Art == Berichtsart.Einrichtung)
            punkte.AddRange(_daten.Schritte.Where(s => s.Nachpruefen).Select(s =>
                $"Nochmals prüfen: {Schrittname(s.Schritt)}. Seit der Bestätigung haben sich die Sollwerte geändert."));

        // Im Prüfbericht in der Reihenfolge der Stufen, sonst in der Reihenfolge der Tabelle.
        var abweichend = Zeilen().SelectMany(g => g.Werte).Where(Weicht)
            .OrderBy(id => _vorschlaege.TryGetValue(id, out var v) ? (int)v.Stufe : int.MaxValue);
        foreach (var id in abweichend)
        {
            var vorschlag = _daten.Art == Berichtsart.Pruefung ? _vorschlaege[id] : null;
            var einheit = _soll.GetValueOrDefault(id)?.Einheit;
            var stufe = vorschlag is null ? "" : $"{Stufenname(vorschlag.Stufe)}: ";
            var begruendet = _entscheidungen.GetValueOrDefault(id) is { Entscheid: Entscheid.Abgelehnt }
                ? " Begründet, siehe unten."
                : "";
            punkte.Add($"{stufe}Abweichung bei {Name(id)}: " +
                $"Ist {MitEinheit(vorschlag?.Ist ?? _ist[id].Wert, einheit)}, " +
                $"Soll {MitEinheit(vorschlag?.Soll ?? _soll[id].Wert!, einheit)}.{begruendet}");
        }

        punkte.AddRange(_daten.Schritte.Where(s => s.Stand == Schrittstand.Spaeter)
            .Select(s => $"Auf später verschoben: {Schrittname(s.Schritt)}"));
        // Eine Prüfung geht keine Einrichtungsschritte durch, dort wäre jeder «offen».
        if (_daten.Art == Berichtsart.Einrichtung)
            punkte.AddRange(_daten.Schritte.Where(s => s.Stand == Schrittstand.Offen)
                .Select(s => $"Noch offen: {Schrittname(s.Schritt)}"));

        var gezeigt = Zeilen().SelectMany(g => g.Werte).Where(_soll.ContainsKey).ToList();
        punkte.AddRange(gezeigt.Where(id => _soll[id].Wert is null).Select(id =>
            _ist.TryGetValue(id, out var ist)
                ? $"Kein Sollwert für {Name(id)}: {Herkunftstext(ist)} {MitEinheit(ist.Wert, _soll[id].Einheit)}."
                : $"Kein Sollwert für {Name(id)}, noch kein Wert eingetragen."));
        punkte.AddRange(gezeigt.Where(id => _soll[id] is { Wert: not null, Status: RegelStatus.Offen })
            .Select(id => $"Sollwert unbestätigt: {Name(id)}"));

        var unbestaetigt = gezeigt.Count(id => !_ist.ContainsKey(id));
        if (unbestaetigt > 0)
            punkte.Add($"Ohne Istwert und damit nicht bestätigt: {unbestaetigt} von {gezeigt.Count} Werten.");

        if (_daten.NichtGeprueft.Count > 0)
            punkte.Add("Nicht geprüft: " +
                string.Join(", ", _daten.NichtGeprueft.Select(Name).Distinct(StringComparer.Ordinal)) + ".");

        punkte.AddRange(_daten.Aenderungen.Where(a => a.IstUngeklaert(_daten.Aenderungen))
            .OrderBy(a => a.Begonnen)
            .Select(a => $"Ergebnis einer Änderung am Gerät unbekannt: {a.Bezeichnung}, {Zeitpunkt(a.Begonnen)}. Am Display prüfen."));

        punkte.AddRange(_fotos.Where(f => f.Bild.Fehler is not null)
            .Select(f => $"Foto nicht darstellbar, {Fotoname(f.Foto)}: {f.Bild.Fehler}"));

        Liste(punkte.Count > 0 ? punkte : ["Keine offenen Punkte."]);

        if (_daten.Soll.Hinweise.Count > 0)
        {
            var titel = Absatz(_seite.AddParagraph(), "Hinweise");
            titel.Format.Font.Bold = true;
            titel.Format.SpaceBefore = Unit.FromPoint(6);
            titel.Format.KeepWithNext = true;
            Liste(_daten.Soll.Hinweise.Select(h => h.Text));
        }
    }

    private void Liste(IEnumerable<string> punkte)
    {
        foreach (var punkt in punkte)
        {
            var absatz = Absatz(_seite.AddParagraph(), "• " + punkt);
            absatz.Format.LeftIndent = Unit.FromCentimeter(0.35);
            absatz.Format.FirstLineIndent = Unit.FromCentimeter(-0.3);
            absatz.Format.SpaceAfter = Unit.FromPoint(1.5);
        }
    }

    // Die Zeilen der Tabelle in der Reihenfolge der Einrichtung: je Schritt seine Werte,
    // am Ende als Gruppe ohne Schritt, was zu keinem Feld gehört.
    private IReadOnlyList<(SchrittMitStand? Schritt, List<string> Werte)> Zeilen()
    {
        var gruppen = _daten.Schritte
            .Select(s => ((SchrittMitStand?)s, s.Schritt.Felder.Select(f => f.SollwertId).ToList()))
            .ToList();
        var mitFeld = gruppen.SelectMany(g => g.Item2).ToHashSet(StringComparer.Ordinal);

        // Niedervolt hat für den Betrieb kein eigenes Feld, er steht gleich nach der Inbetriebnahme.
        if (_soll.ContainsKey(Betriebsstrom) && !mitFeld.Contains(Betriebsstrom))
        {
            var gruppe = gruppen.FirstOrDefault(g => g.Item2.Contains(Inbetriebnahmestrom));
            if (gruppe.Item2 is { } werte)
            {
                werte.Insert(werte.IndexOf(Inbetriebnahmestrom) + 1, Betriebsstrom);
                mitFeld.Add(Betriebsstrom);
                // Ohne eigenen Befund wäre es dieselbe Zeile zweimal.
                if (!_ist.ContainsKey(Betriebsstrom) && !_vorschlaege.ContainsKey(Betriebsstrom)
                    && _daten.Art == Berichtsart.Einrichtung)
                    werte.Remove(Betriebsstrom);
            }
        }

        // Das Feld bleibt am Gerät dasselbe, die Zeile der Inbetriebnahme entfällt in der Prüfung.
        if (_daten.Art == Berichtsart.Pruefung)
            foreach (var (_, werte) in gruppen)
                werte.Remove(Inbetriebnahmestrom);

        var uebrige = _daten.Soll.Werte.Select(w => w.Id)
            .Concat(_daten.Ist.Select(w => w.SollwertId))
            .Where(id => !mitFeld.Contains(id))
            .Distinct(StringComparer.Ordinal)
            .ToList();
        if (uebrige.Count > 0)
            gruppen.Add((null, uebrige));
        return gruppen;
    }

    private void Werte()
    {
        Ueberschrift(_daten.Art == Berichtsart.Pruefung ? "Geprüfte Werte" : "Eingestellte Werte");
        if (_daten.Schritte.Any(s => s.Schritt.MenueStatus == RegelStatus.Offen))
        {
            var hinweis = Absatz(_seite.AddParagraph(), "Die Menünamen am Gerät sind noch nicht bestätigt.");
            hinweis.Format.Font.Color = Grau;
            hinweis.Format.SpaceAfter = Unit.FromPoint(4);
            hinweis.Format.KeepWithNext = true;
        }

        var tabelle = _seite.AddTable();
        tabelle.TopPadding = tabelle.BottomPadding = Unit.FromPoint(2.5);
        foreach (var breite in Spalten)
            tabelle.AddColumn(Unit.FromCentimeter(breite));

        var kopf = tabelle.AddRow();
        kopf.HeadingFormat = true;
        kopf.Format.Font.Bold = true;
        kopf.Borders.Bottom.Width = 1.2;
        kopf.Borders.Bottom.Color = Blau;
        string[] titel = ["Einstellung", "Soll", "Ist", "Quelle", "Status"];
        for (var i = 0; i < titel.Length; i++)
            Absatz(kopf.Cells[i].AddParagraph(), titel[i]);

        foreach (var (schritt, werte) in Zeilen())
        {
            var gruppe = Gruppenzeile(tabelle, schritt);
            // Ein Schritt bleibt ganz auf einer Seite. «Weitere Werte» kann länger als eine Seite sein,
            // dort bleibt nur die Überschrift bei der ersten Zeile.
            gruppe.KeepWith = schritt is null ? Math.Min(1, werte.Count) : werte.Count;
            foreach (var id in werte)
                Wertzeile(tabelle, id);
        }
    }

    private Row Gruppenzeile(Table tabelle, SchrittMitStand? schritt)
    {
        var zeile = tabelle.AddRow();
        zeile.Shading.Color = Flaeche;
        zeile.Cells[0].MergeRight = Spalten.Length - 1;
        var zelle = zeile.Cells[0];
        if (schritt is null)
        {
            Absatz(zelle.AddParagraph(), "Weitere Werte").Format.Font.Bold = true;
            return zeile;
        }

        var s = schritt.Schritt;
        var zusatz = new List<string>();
        if (_daten.Art == Berichtsart.Einrichtung)
            zusatz.Add(schritt.Nachpruefen ? Nochmals : schritt.Stand switch
            {
                Schrittstand.Erledigt => "erledigt",
                Schrittstand.Spaeter => "später",
                _ => "offen",
            });

        var absatz = zelle.AddParagraph();
        absatz.AddFormattedText(Sauber(Schrittname(s)), TextFormat.Bold);
        absatz.AddText(Sauber($"   {s.Menue} > {s.Seite}"));
        if (zusatz.Count > 0)
            absatz.AddText("   –   " + string.Join(", ", zusatz));
        if (OhneFoto(schritt))
            absatz.AddFormattedText((zusatz.Count > 0 ? ", " : "   –   ") + "Foto fehlt", TextFormat.Bold);
        return zeile;
    }

    private void Wertzeile(Table tabelle, string id)
    {
        var zeile = tabelle.AddRow();
        zeile.Borders.Bottom.Width = 0.4;
        zeile.Borders.Bottom.Color = Linie;

        var soll = _soll.GetValueOrDefault(id);
        var ist = _ist.GetValueOrDefault(id);
        var weicht = Weicht(id);
        var ueberholt = BestaetigungUeberholt(id);

        var feld = _daten.Schritte.SelectMany(s => s.Schritt.Felder).FirstOrDefault(f => f.SollwertId == id);
        // Ohne eigenes Feld ist es beim Betriebsstrom dasselbe wie bei der Inbetriebnahme.
        feld ??= id == Betriebsstrom
            ? _daten.Schritte.SelectMany(s => s.Schritt.Felder).FirstOrDefault(f => f.SollwertId == Inbetriebnahmestrom)
            : null;
        var erklaerung = Bezeichnungen.Erklaerung(id);
        var (gross, klein) = feld is null ? (erklaerung, null)
            : Bezeichnungen.IstKurz(feld.Name) ? (erklaerung, $"am Gerät: {feld.Name}")
            : (feld.Name, erklaerung);
        Absatz(zeile.Cells[0].AddParagraph(), gross).Format.Font.Bold = true;
        if (klein is not null)
            Klein(zeile.Cells[0], klein);

        Absatz(zeile.Cells[1].AddParagraph(), soll is null ? "kein Sollwert"
            : soll.Wert is null ? "offen"
            : MitEinheit(soll.Wert, soll.Einheit));
        if (soll is { Wert: not null, Status: RegelStatus.Offen })
            Klein(zeile.Cells[1], "unbestätigt");

        if (ist is null)
            Absatz(zeile.Cells[2].AddParagraph(), "–");
        else if (soll is { Status: RegelStatus.Offen })
            Absatz(zeile.Cells[2].AddParagraph(), $"offen, {Herkunftstext(ist)}: {MitEinheit(ist.Wert, soll.Einheit)}");
        else
        {
            var wert = Absatz(zeile.Cells[2].AddParagraph(), MitEinheit(ist.Wert, soll?.Einheit));
            wert.Format.Font.Bold = weicht;
            Klein(zeile.Cells[2], ist.Herkunft == Herkunft.Ausgelesen ? "ausgelesen" : "abgetippt");
        }

        if (soll is not null)
            Absatz(zeile.Cells[3].AddParagraph(), $"{soll.Quelle.Dokument} {soll.Quelle.Stelle.Replace("S. ", $"S.{Geschuetzt}")}");
        else
            Absatz(zeile.Cells[3].AddParagraph(), "–");

        // Felder wie die Änderungssperre haben nie einen Sollwert, da gibt es nichts zu bestätigen.
        var status = soll is null && feld is not null ? "ohne Sollwert"
            : ist is null ? "nicht bestätigt"
            : ueberholt ? Nochmals
            : soll is null ? "eingetragen"
            : soll.Wert is null ? "offen"
            : weicht ? Abweichung
            : _nichtGeprueft.Contains(id) ? "nicht geprüft"
            : soll.Status == RegelStatus.Offen ? "Sollwert unbestätigt"
            : "bestätigt";
        var absatz = Absatz(zeile.Cells[4].AddParagraph(), status);
        if (weicht || ueberholt)
        {
            // Wort und Rahmen, damit es auch im Schwarzweissdruck auffällt.
            absatz.Format.Font.Bold = true;
            zeile.Cells[2].Shading.Color = zeile.Cells[4].Shading.Color = Warnflaeche;
            zeile.Cells[4].Borders.Left.Width = 3;
            zeile.Cells[4].Borders.Left.Color = Colors.Black;
            if (_entscheidungen.GetValueOrDefault(id) is { Entscheid: Entscheid.Abgelehnt } && weicht)
                Klein(zeile.Cells[4], "begründet");
        }
    }

    // Im Prüfbericht entscheidet allein die Prüfung. In der Einrichtung zählt der eigene Vergleich,
    // aber nur gegen einen bestätigten Sollwert.
    private bool Weicht(string id) =>
        _daten.Art == Berichtsart.Pruefung
            ? _vorschlaege.ContainsKey(id)
            : _soll.GetValueOrDefault(id) is { Wert: not null, Status: RegelStatus.Bestaetigt } soll
                && _ist.TryGetValue(id, out var ist)
                && !_nichtGeprueft.Contains(id)
                && !BestaetigungUeberholt(id)
                && !Vergleich.Gleich(soll, ist.Wert);

    // Von Hand bestätigt, aber für andere Eckdaten. Das ist weder richtig noch eine Abweichung.
    private bool BestaetigungUeberholt(string id) =>
        _daten.Art == Berichtsart.Einrichtung
        && _ist.GetValueOrDefault(id) is { Herkunft: Herkunft.Abgetippt }
        && _daten.Schritte.Any(s => s.Nachpruefen && s.Schritt.Felder.Any(f => f.SollwertId == id));

    // Abgelehnt und noch gültig: Entspricht der Wert inzwischen dem Sollwert, ist der Entscheid überholt.
    private IEnumerable<Entscheidung> Ablehnungen() =>
        _daten.Entscheidungen.Where(e => e.Entscheid == Entscheid.Abgelehnt && !Ueberholt(e.SollwertId));

    private bool Ueberholt(string id) =>
        !_vorschlaege.ContainsKey(id)
        && _soll.GetValueOrDefault(id) is { Wert: not null } soll
        && _ist.TryGetValue(id, out var ist)
        && (_daten.Art == Berichtsart.Pruefung ? !_nichtGeprueft.Contains(id) : Vergleich.Gleich(soll, ist.Wert));

    private void Pruefvorschlaege()
    {
        var ohneVorschlag = Ablehnungen().Where(e => !_vorschlaege.ContainsKey(e.SollwertId)).ToList();
        if (_daten.Vorschlaege.Count == 0 && ohneVorschlag.Count == 0)
            return;

        Ueberschrift("Vorschläge der Prüfung");
        foreach (var v in _daten.Vorschlaege)
        {
            var entscheidung = _entscheidungen.GetValueOrDefault(v.SollwertId);
            var einheit = _soll.GetValueOrDefault(v.SollwertId)?.Einheit;
            var zeilen = new List<string>
            {
                $"Stufe: {Stufenname(v.Stufe)} · Ist: {MitEinheit(v.Ist, einheit)} · Soll: {MitEinheit(v.Soll, einheit)}",
                $"Entscheid: {entscheidung?.Entscheid ?? Entscheid.Offen}",
                $"Grund: {v.Grund}",
                $"Wirkung: {v.Wirkung}",
                $"Am Display: {v.Menuepfad}",
            };
            if (entscheidung is { Entscheid: Entscheid.Abgelehnt })
                zeilen.Add($"Begründung: {entscheidung.Begruendung}");
            Block(Name(v.SollwertId), zeilen);
        }

        foreach (var e in ohneVorschlag)
            Block(Name(e.SollwertId), ["Entscheid: Abgelehnt", $"Begründung: {e.Begruendung}"]);
    }

    private void Abgelehnte()
    {
        var abgelehnt = Ablehnungen().ToList();
        if (abgelehnt.Count == 0)
            return;

        Ueberschrift("Abgelehnte Vorschläge");
        foreach (var e in abgelehnt)
        {
            var soll = _soll.GetValueOrDefault(e.SollwertId);
            var zeilen = new List<string>();
            if (soll?.Wert is { } wert)
                zeilen.Add($"Vorgeschlagen: {MitEinheit(wert, soll.Einheit)}");
            if (_ist.TryGetValue(e.SollwertId, out var ist))
                zeilen.Add($"Eingestellt: {MitEinheit(ist.Wert, soll?.Einheit)}");
            zeilen.Add($"Begründung: {e.Begruendung}");
            Block(Name(e.SollwertId), zeilen);
        }
    }

    // Was die App am Gerät geschrieben hat, in der Reihenfolge, in der es geschah.
    private void Aenderungen()
    {
        if (_daten.Aenderungen.Count == 0)
            return;

        Ueberschrift("Änderungen am Gerät");
        var tabelle = _seite.AddTable();
        tabelle.TopPadding = tabelle.BottomPadding = Unit.FromPoint(2.5);
        foreach (var breite in new[] { 4.6, 2.4, 3.7, 2.7, 4.0 })
            tabelle.AddColumn(Unit.FromCentimeter(breite));

        var kopf = tabelle.AddRow();
        kopf.HeadingFormat = true;
        kopf.Format.Font.Bold = true;
        kopf.Borders.Bottom.Width = 1.2;
        kopf.Borders.Bottom.Color = Blau;
        string[] titel = ["Einstellung", "Vorher", "Neu", "Zurückgelesen", "Ergebnis"];
        for (var i = 0; i < titel.Length; i++)
            Absatz(kopf.Cells[i].AddParagraph(), titel[i]);

        foreach (var a in _daten.Aenderungen.OrderBy(a => a.Begonnen))
        {
            var zeile = tabelle.AddRow();
            zeile.Borders.Bottom.Width = 0.4;
            zeile.Borders.Bottom.Color = Linie;
            Absatz(zeile.Cells[0].AddParagraph(), a.Bezeichnung).Format.Font.Bold = true;
            Klein(zeile.Cells[0], Zeitpunkt(a.Begonnen));
            if (a.MachtRueckgaengig is not null)
                Klein(zeile.Cells[0], a.Stand == Schreibstand.Bestaetigt ? "alter Wert zurückgeschrieben" : "alten Wert zurückschreiben");
            Absatz(zeile.Cells[1].AddParagraph(), a.VorherText);
            Absatz(zeile.Cells[2].AddParagraph(), a.NachherText);
            if (a.WertStatus == RegelStatus.Offen && a.MachtRueckgaengig is null)
                Klein(zeile.Cells[2], "offen, vom Installateur");
            Absatz(zeile.Cells[3].AddParagraph(), a.GelesenText.Length > 0 ? a.GelesenText : "–");
            var ergebnis = Absatz(zeile.Cells[4].AddParagraph(), a.Stand switch
            {
                Schreibstand.Bestaetigt => "geschrieben und zurückgelesen",
                Schreibstand.NichtUebernommen => "nicht übernommen",
                Schreibstand.Abgelehnt => "abgelehnt, nichts geändert",
                _ => "Ergebnis unbekannt",
            });
            if (a.Hinweis.Length > 0)
                Klein(zeile.Cells[4], a.Hinweis);
            if (a.Stand != Schreibstand.Bestaetigt)
            {
                ergebnis.Format.Font.Bold = true;
                zeile.Cells[4].Shading.Color = Warnflaeche;
            }
        }
    }

    private static string Zeitpunkt(DateTimeOffset zeit) =>
        zeit.ToString("dd.MM.yyyy, HH:mm", CultureInfo.InvariantCulture);

    private void Block(string titel, IEnumerable<string> zeilen)
    {
        var absatz = _seite.AddParagraph();
        absatz.Format.KeepTogether = true;
        absatz.Format.SpaceAfter = Unit.FromPoint(8);
        absatz.AddFormattedText(Sauber(titel), TextFormat.Bold);
        foreach (var zeile in zeilen)
        {
            absatz.AddLineBreak();
            Fuelle(absatz, zeile);
        }
    }

    private void Bemerkung()
    {
        if (string.IsNullOrWhiteSpace(_daten.Bemerkung))
            return;

        Ueberschrift("Bemerkung");
        Absatz(_seite.AddParagraph(), _daten.Bemerkung.Trim());
    }

    // Zwei Fotos je Zeile. Der Titel ist die Kopfzeile der Tabelle und steht so auf jeder Fotoseite.
    private void Fotos()
    {
        if (_fotos.Count == 0)
            return;

        var tabelle = _seite.AddTable();
        tabelle.LeftPadding = 0;
        tabelle.AddColumn(Unit.FromCentimeter(Breite / 2));
        tabelle.AddColumn(Unit.FromCentimeter(Breite / 2));
        var kopf = tabelle.AddRow();
        kopf.HeadingFormat = true;
        kopf.Cells[0].MergeRight = 1;
        kopf.Cells[0].AddParagraph("Fotos").Style = StyleNames.Heading1;

        Row? zeile = null;
        for (var i = 0; i < _fotos.Count; i++)
        {
            if (i % 2 == 0)
            {
                zeile = tabelle.AddRow();
                zeile.BottomPadding = Unit.FromPoint(10);
            }

            var zelle = zeile!.Cells[i % 2];
            var (foto, bild) = _fotos[i];
            Absatz(zelle.AddParagraph(), Fotoname(foto)).Format.SpaceAfter = Unit.FromPoint(3);
            if (bild.Daten is null)
            {
                Absatz(zelle.AddParagraph(), $"Kein Bild. {bild.Fehler}").Format.Font.Bold = true;
                continue;
            }

            var grafik = zelle.AddParagraph().AddImage("base64:" + Convert.ToBase64String(bild.Daten));
            grafik.LockAspectRatio = true;
            const double feldbreite = 8.2, feldhoehe = 8.0;
            if (bild.Breite * feldhoehe >= bild.Hoehe * feldbreite)
                grafik.Width = Unit.FromCentimeter(feldbreite);
            else
                grafik.Height = Unit.FromCentimeter(feldhoehe);
        }
    }

    private SchrittMitStand? SchrittZu(string schrittId) =>
        _daten.Schritte.FirstOrDefault(s => s.Schritt.Id == schrittId);

    // Nur die Einrichtung nimmt Fotos zu einem Schritt auf. Bei einer bestehenden Anlage fehlt keines.
    private bool OhneFoto(SchrittMitStand s) =>
        _daten.Art == Berichtsart.Einrichtung
        && s.Schritt.Sicherheitsrelevant
        && !_fotos.Any(f => f.Foto.SchrittId == s.Schritt.Id && f.Bild.Daten is not null);

    private static string Schrittname(Schritt s) => $"Schritt {s.Nr}: {s.Titel}";

    private string Fotoname(Foto foto) =>
        SchrittZu(foto.SchrittId) is { } s ? Schrittname(s.Schritt)
            : Typenschild.Name(foto.SchrittId) ?? "Weiteres Foto";

    private static string Stufenname(Stufe stufe) => stufe switch
    {
        Stufe.Sicherheit => "Sicherheit",
        Stufe.Fehler => "Fehler",
        _ => "Optimierung",
    };

    private string Name(string sollwertId) => Bezeichnungen.Voll(_daten.Schritte, sollwertId);

    private static string Herkunftstext(Istwert ist) =>
        ist.Herkunft == Herkunft.Ausgelesen ? "ausgelesen" : "von Hand";

    // Die Einheit nur an Zahlen, die noch keine tragen.
    private static string MitEinheit(string wert, string? einheit) =>
        einheit is not null && Zahleneingabe.Lies(wert, out _)
            && !wert.TrimEnd().EndsWith(einheit, StringComparison.OrdinalIgnoreCase)
            ? $"{wert.Trim()}{Geschuetzt}{einheit}"
            : wert.Trim();

    private void Ueberschrift(string text) => _seite.AddParagraph(text, StyleNames.Heading1);

    private static void Klein(Cell zelle, string text)
    {
        var absatz = Absatz(zelle.AddParagraph(), text);
        absatz.Format.Font.Size = 8;
        absatz.Format.Font.Color = Grau;
    }

    private static Paragraph Absatz(Paragraph absatz, string text)
    {
        Fuelle(absatz, text);
        return absatz;
    }

    private static void Fuelle(Paragraph absatz, string text)
    {
        var zeilen = text.ReplaceLineEndings("\n").Split('\n');
        for (var i = 0; i < zeilen.Length; i++)
        {
            if (i > 0)
                absatz.AddLineBreak();
            absatz.AddText(Sauber(zeilen[i]));
        }
    }

    // Ersetzt, was die Schrift nicht kann, und erlaubt in sehr langen Wörtern einen Umbruch.
    private static string Sauber(string text)
    {
        const int LaengstesWort = 24;
        var ergebnis = new StringBuilder(text.Length);
        var wortlaenge = 0;
        foreach (var zeichen in Zusammengesetzt(text).EnumerateRunes())
        {
            // Das geschützte Leerzeichen bleibt, es hält Zahl und Einheit zusammen.
            if (zeichen.Value != Geschuetzt && (Rune.IsWhiteSpace(zeichen) || Rune.IsControl(zeichen)))
            {
                ergebnis.Append(' ');
                wortlaenge = 0;
                continue;
            }

            if (++wortlaenge > LaengstesWort)
            {
                ergebnis.Append('\u00AD'); // Bedingter Trennstrich, sichtbar nur am Zeilenende.
                wortlaenge = 1;
            }

            // Noto Sans hat das lange Minus nicht.
            if (zeichen.Value == 0x2212)
                ergebnis.Append('-');
            else if (NotoSchrift.Kennt(zeichen.Value))
                ergebnis.Append(zeichen.ToString());
            else
                ergebnis.Append('?');
        }
        return ergebnis.ToString();
    }

    // Zerlegte Umlaute wieder zu einem Zeichen. Ungültiges UTF-16 bleibt, wie es ist.
    private static string Zusammengesetzt(string text)
    {
        try
        {
            return text.Normalize(NormalizationForm.FormC);
        }
        catch (ArgumentException)
        {
            return text;
        }
    }
}
