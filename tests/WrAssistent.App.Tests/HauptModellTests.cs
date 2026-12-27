using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Headless;
using WrAssistent.App.AnsichtModelle;
using WrAssistent.Daten;

namespace WrAssistent.App.Tests;

public sealed class HauptModellTests : IDisposable
{
    private readonly Testumgebung _t = new();

    public void Dispose() => _t.Dispose();

    [AvaloniaFact]
    public void Kopfzeile_zeigt_das_Logo_und_das_Fenster_sein_Symbol()
    {
        var fenster = _t.Zeige();

        Assert.Contains(fenster.Sichtbar<Viewbox>(), b => b.Name == "Logo" && b.Bounds is { Width: 34, Height: 34 });
        Assert.NotNull(fenster.Icon);
    }

    [AvaloniaFact]
    public void Erster_Start_zeigt_den_Einstieg()
    {
        var fenster = _t.Zeige();

        Assert.Contains("Erfasse deine erste Anlage", fenster.Texte());
        Assert.Contains("Noch nicht gesichert", fenster.Texte());
        Assert.DoesNotContain("Fortschritt", fenster.Texte());

        fenster.Knopf("Bestehende prüfen").Command!.Execute(null);
        var neu = Assert.IsType<NeueAnlageModell>(_t.Haupt.Inhalt);
        neu.NeuerName = "Familie Beispiel";
        neu.AnlegenCommand.Execute(null);
        Assert.Equal(Anlagenart.Bestand, _t.Haupt.Gewaehlt!.Art);
    }

    [AvaloniaFact]
    public void Startseite_zeigt_die_laufende_Einrichtung()
    {
        _t.Lege(name: "Werkstatt Muster", ort: "Uster");
        _t.Lege(erledigt: 5);
        _t.StarteNeu();

        var fenster = _t.Zeige();

        Assert.Contains("Haus Beispiel, Schritt 6 von 11", fenster.Texte());
        Assert.Contains("5 von 11 Schritten", fenster.Texte());
        fenster.Knopf("Einrichtung fortsetzen").Command!.Execute(null);
        Assert.IsType<EinrichtungModell>(_t.Haupt.Inhalt);
        Assert.Equal("Haus Beispiel", _t.Haupt.Gewaehlt!.Name);
    }

    [AvaloniaFact]
    public void Ohne_angemeldete_Einrichtung_kein_toter_Knopf()
    {
        using var t = new Testumgebung(mitEinrichtung: false);
        var anlage = t.Lege(erledigt: 2);
        t.StarteNeu();
        var fenster = t.Zeige();
        Assert.Contains(fenster.Sichtbar<Button>(), b => b.Content as string == "Anlage öffnen");

        t.Oeffne(anlage);
        Testumgebung.Ruhe();

        Assert.DoesNotContain("Einrichtung", t.Haupt.Reiter.Select(r => r.Name));
        Assert.DoesNotContain(fenster.Sichtbar<Button>(), b => b.Name == "Weiter");
    }

    // So meldet eine weitere Ansicht sich an, ohne den Rahmen zu ändern.
    [AvaloniaFact]
    public void Neue_Ansicht_braucht_nur_eine_Anmeldung()
    {
        var register = Registrierung.Standard()
            .Bereich<Testbereich, TextBlock>("test", "Testbereich", 50, _ => new Testbereich())
            .Reiter<Testreiter, CheckBox>("testreiter", "Testreiter", 50, (_, a) => new Testreiter(a.Name));
        var anlage = _t.Lege();
        using var dienste = new Dienste(Datenbank.Oeffne(_t.Pfad), new Deye.DeyeModul());
        using var haupt = new HauptModell(dienste, register);
        var fenster = new Hauptfenster(() => haupt);
        fenster.Show();

        fenster.Knopf("Testbereich").Command!.Execute(null);
        var bereich = Assert.IsType<Testbereich>(haupt.Inhalt);
        haupt.OeffneAnlage(anlage.Id);
        Testumgebung.Ruhe();
        Assert.True(bereich.Geschlossen);

        fenster.Knopf("Testreiter").Command!.Execute(null);
        Testumgebung.Ruhe();
        Assert.Equal("Haus Beispiel", Assert.IsType<Testreiter>(haupt.Inhalt).Name);
        Assert.Single(fenster.Sichtbar<CheckBox>());
        fenster.Close();
    }

    [AvaloniaFact]
    public void Loeschen_fragt_nach_und_nimmt_Fotos_mit()
    {
        var anlage = _t.Lege();
        var bild = Path.Combine(Path.GetDirectoryName(_t.Pfad)!, "test.png");
        File.WriteAllBytes(bild, Convert.FromBase64String(
            "iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAYAAAAfFcSJAAAADUlEQVR42mNk+M9QDwADhgGAWjR9awAAAABJRU5ErkJggg=="));
        var foto = _t.Haupt.Dienste.Fotos.Importiere(anlage.Id, "netzcode", bild);
        var datei = _t.Haupt.Dienste.Fotos.Pfad(foto);
        _t.Oeffne(anlage);
        var fenster = _t.Zeige();

        fenster.Knopf("Anlage löschen").Command!.Execute(null);
        Testumgebung.Ruhe();
        Assert.Contains("«Haus Beispiel» löschen?", fenster.Texte());
        Assert.Equal("Nein", (fenster.FocusManager!.GetFocusedElement() as Control)?.Name);

        fenster.KeyPressQwerty(PhysicalKey.Escape, RawInputModifiers.None);
        Assert.Null(_t.Haupt.Rueckfrage);
        Assert.Single(_t.Speicher.Alle());

        _t.Haupt.FrageLoeschen(_t.Haupt.Gewaehlt!);
        _t.Haupt.Rueckfrage!.Ja.Execute(null);
        Assert.Empty(_t.Speicher.Alle());
        Assert.False(File.Exists(datei));
        Assert.IsType<StartModell>(_t.Haupt.Inhalt);
    }

    [AvaloniaFact]
    public void Ungueltige_Eingabe_geht_nicht_still_verloren()
    {
        var m = _t.Oeffne(_t.Lege());
        var fenster = _t.Zeige();
        m.WpText = "abc";

        _t.Haupt.OeffneBereich(BereichId.Anlagen);
        Assert.NotNull(_t.Haupt.Rueckfrage);
        _t.Haupt.Rueckfrage.Nein.Execute(null);
        Assert.Same(m, _t.Haupt.Inhalt);

        fenster.Close();
        Assert.True(fenster.IsVisible);
        Assert.Equal("App trotzdem schliessen?", _t.Haupt.Rueckfrage!.Titel);
        _t.Haupt.Rueckfrage.Ja.Execute(null);
        Assert.False(fenster.IsVisible);
    }

    public sealed class Testbereich : IDisposable
    {
        public bool Geschlossen { get; private set; }

        public void Dispose() => Geschlossen = true;
    }

    public sealed record Testreiter(string Name);
}
