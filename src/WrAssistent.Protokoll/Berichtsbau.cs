using System.Text;
using MigraDoc.DocumentObjectModel;
using SkiaSharp;
using WrAssistent.Daten;
using WrAssistent.Protokoll.Schrift;

namespace WrAssistent.Protokoll;

// Was jedes PDF der App gleich macht: Seite, Schrift, Farben, Firmenkopf und sauberer Text.
internal static class Berichtsbau
{
    public const char Geschuetzt = '\u00A0';

    // Nutzbare Breite auf A4 in Zentimetern.
    public const double Breite = 17.4;

    public static readonly Color Blau = new(36, 64, 214);
    public static readonly Color Grau = new(74, 84, 120);
    public static readonly Color Linie = new(188, 196, 218);
    public static readonly Color Flaeche = new(237, 240, 248);
    public static readonly Color Warnflaeche = new(255, 228, 214);

    /// <param name="fusstext">Steht unten rechts auf jeder Seite, vor der Seitenzahl.</param>
    public static void Richte(Document dokument, Section seite, string fusstext)
    {
        dokument.Info.Author = "";

        var normal = dokument.Styles[StyleNames.Normal]!;
        normal.Font.Name = NotoSchrift.Familie;
        normal.Font.Size = 9.5;
        var ueberschrift = dokument.Styles[StyleNames.Heading1]!;
        ueberschrift.Font.Size = 12.5;
        ueberschrift.Font.Bold = true;
        ueberschrift.Font.Color = Blau;
        ueberschrift.ParagraphFormat.SpaceBefore = Unit.FromPoint(14);
        ueberschrift.ParagraphFormat.SpaceAfter = Unit.FromPoint(6);
        ueberschrift.ParagraphFormat.KeepWithNext = true;

        var layout = seite.PageSetup;
        layout.PageFormat = PageFormat.A4;
        layout.PageWidth = Unit.FromCentimeter(21);
        layout.PageHeight = Unit.FromCentimeter(29.7);
        layout.LeftMargin = layout.RightMargin = Unit.FromCentimeter(1.8);
        layout.TopMargin = Unit.FromCentimeter(1.6);
        layout.BottomMargin = Unit.FromCentimeter(2);
        layout.FooterDistance = Unit.FromCentimeter(0.8);

        var fuss = seite.Footers.Primary.AddParagraph();
        fuss.Format.Alignment = ParagraphAlignment.Right;
        fuss.Format.Font.Size = 8;
        fuss.Format.Font.Color = Grau;
        fuss.AddText($"{fusstext}  ·  Seite ");
        fuss.AddPageField();
        fuss.AddText(" von ");
        fuss.AddNumPagesField();
    }

    // Links die Angaben, rechts das Logo, darunter eine Linie. Ohne Angaben beginnt die Seite mit dem Titel.
    public static void Firmenkopf(Section seite, Firma firma)
    {
        const double logobreite = 5.5, logohoehe = 2.2, cmJePixel = 2.54 / 150;
        var masse = firma.Logo is { } daten ? SKBitmap.DecodeBounds(daten) : SKImageInfo.Empty;
        var hatLogo = masse is { Width: > 0, Height: > 0 };
        string[] zeilen = [.. new[] { firma.Name, firma.Adresse, firma.Telefon }
            .Select(z => z.Trim()).Where(z => z.Length > 0)];
        if (zeilen.Length == 0 && !hatLogo)
            return;

        var tabelle = seite.AddTable();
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

        seite.AddParagraph().Format.SpaceAfter = Unit.FromPoint(2);
    }

    public static Paragraph Absatz(Paragraph absatz, string text)
    {
        Fuelle(absatz, text);
        return absatz;
    }

    public static void Fuelle(Paragraph absatz, string text)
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
    public static string Sauber(string text)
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
    public static string Zusammengesetzt(string text)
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
