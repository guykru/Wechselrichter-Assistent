using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using WrAssistent.App.AnsichtModelle;
using WrAssistent.Daten;
using WrAssistent.Kern;

namespace WrAssistent.App.Tests;

public sealed class AnlageAnsichtTests : IDisposable
{
    private readonly Testumgebung _t = new();

    public void Dispose() => _t.Dispose();

    [AvaloniaFact]
    public void Rechner_zeigt_Formel_und_Quelle()
    {
        _t.Oeffne(_t.Lege());

        var texte = _t.Zeige().Texte();

        Assert.Contains("240 A", texte);
        Assert.Contains("Antwort 4", texte);
        Assert.Contains("4 × 100 Ah", texte);
        Assert.Contains(texte, x => x.Contains("0.5 C, also 200 A"));
    }

    [AvaloniaFact]
    public void Offener_Wert_ist_eingebbar()
    {
        var anlage = _t.Lege(Testumgebung.Zwoelf with { ModellId = "lv-15" });
        _t.Oeffne(anlage);
        var fenster = _t.Zeige();

        Assert.Contains("offen", fenster.Texte());
        var feld = fenster.Sichtbar<TextBox>()
            .Single(b => AutomationProperties.GetName(b) == "Max A Charge, eingestellter Wert in A");
        feld.Focus();
        fenster.KeyTextInput("180,5");
        fenster.KeyPressQwerty(PhysicalKey.Enter, RawInputModifiers.None);

        var ist = Assert.Single(_t.Speicher.Istwerte(anlage.Id));
        Assert.Equal(("batterie.ladestrom", "180.5", Herkunft.Abgetippt), (ist.SollwertId, ist.Wert, ist.Herkunft));
    }

    [AvaloniaFact]
    public void Anderes_Modell_warnt()
    {
        var modell = _t.Oeffne(_t.Lege());
        var fenster = _t.Zeige();
        Assert.Contains("Einrichtung", fenster.Sichtbar<Button>().Select(b => b.Content as string));

        fenster.Sichtbar<RadioButton>().Single(r => AutomationProperties.GetName(r) == "Anderes Modell").IsChecked = true;
        Testumgebung.Ruhe();

        Assert.Contains("Für dieses Modell gibt es keine geprüften Regeln", fenster.Texte());
        Assert.Empty(modell.Sollwerte);
        Assert.DoesNotContain("Berechnete Sollwerte", fenster.Texte());
        Assert.False(modell.EinrichtungMoeglich);
        Assert.DoesNotContain(fenster.Sichtbar<Button>(), b => b.Content is string s && s.StartsWith("Einrichtung"));
    }

    [AvaloniaFact]
    public void CosPhi_ohne_Vorauswahl()
    {
        var modell = _t.Oeffne(_t.Lege(Testumgebung.Zwoelf with { CosPhi = null }));
        var fenster = _t.Zeige();
        var feld = fenster.Finde<ComboBox>("CosPhi");

        Assert.Null(feld.SelectedItem);
        Assert.Null(modell.Eckdaten.CosPhi);
        Assert.Contains(modell.Sollwerte, z => z is { Feld: "Q1", IstOffen: true });

        feld.SelectedItem = "0.92";

        Assert.Equal(0.92m, _t.Speicher.Alle().Single().Eckdaten.CosPhi);
        Assert.Contains(modell.Sollwerte, z => z is { Feld: "Q1 / Q4", IstOffen: false }
            && z.Wert == "43.6 / −43.6\u00a0%");
    }

    [AvaloniaFact]
    public void Neue_Anlage_bittet_um_die_Auswahl()
    {
        _t.Haupt.NeueAnlage();
        var fenster = _t.Zeige();

        Assert.Contains("Noch keine Sollwerte", fenster.Texte());
        Assert.DoesNotContain("Berechnete Sollwerte", fenster.Texte());
        Assert.DoesNotContain(fenster.Sichtbar<RadioButton>(), r => r.IsChecked == true);

        fenster.Sichtbar<RadioButton>().Single(r => AutomationProperties.GetName(r) == "12\u00a0kW Niedervolt").IsChecked = true;
        Testumgebung.Ruhe();
        fenster.Sichtbar<RadioButton>().Single(r => r.Content as string == "5.1\u00a0kWh").IsChecked = true;
        Testumgebung.Ruhe();

        Assert.Equal("–", fenster.Finde<TextBlock>("Anzahl").Text);
        _t.Haupt.Gewaehlt!.MehrModuleCommand.Execute(null);
        Testumgebung.Ruhe();

        Assert.Contains("Berechnete Sollwerte", fenster.Texte());
        Assert.DoesNotContain("Noch keine Sollwerte", fenster.Texte());
    }

    [AvaloniaTheory]
    [InlineData("lv-12")]
    [InlineData("lv-15")]
    [InlineData("anderes")]
    public void Kleiner_Bildschirm(string modellId)
    {
        _t.Oeffne(_t.Lege(Testumgebung.Zwoelf with { ModellId = modellId }));

        PruefeErreichbar(_t.Zeige(1024, 640));
    }

    [AvaloniaTheory]
    [InlineData(true)]
    [InlineData(false)]
    public void Kleiner_Bildschirm_Startseite(bool mitAnlagen)
    {
        if (mitAnlagen)
        {
            _t.Lege(erledigt: 3);
            _t.Lege(name: "Haus mit einem wirklich sehr langen Namen in Oberwinterthur-Hegi", art: Anlagenart.Bestand);
            _t.StarteNeu();
        }

        PruefeErreichbar(_t.Zeige(1024, 640));
    }

    [AvaloniaFact]
    public void Knoepfe_folgen_der_Tastatur()
    {
        _t.Oeffne(_t.Lege());
        var fenster = _t.Zeige();
        var besucht = new HashSet<object>();

        for (var i = 0; i < 60; i++)
        {
            fenster.KeyPressQwerty(PhysicalKey.Tab, RawInputModifiers.None);
            if (fenster.FocusManager!.GetFocusedElement() is { } fokus)
            {
                besucht.Add(fokus);
            }
        }

        // Bei einer Knopfgruppe genügt ein Element, darin führen die Pfeiltasten weiter.
        Assert.All(fenster.Sichtbar<Button>().Where(b => b is not RadioButton && b.IsEffectivelyEnabled
            && b.TemplatedParent is null), b => Assert.Contains(b, besucht));
        Assert.All(fenster.Sichtbar<TextBox>(), b => Assert.Contains(b, besucht));
    }

    [AvaloniaFact]
    public void Eingaben_haben_einen_Namen()
    {
        _t.Oeffne(_t.Lege(Testumgebung.Zwoelf with { ModellId = "lv-15" }));
        var fenster = _t.Zeige();

        foreach (var feld in fenster.Sichtbar<Control>().Where(c => c is TextBox or ComboBox))
        {
            Assert.False(string.IsNullOrEmpty(AutomationProperties.GetName(feld)), feld.Name);
        }
    }

    // Rollt zu jedem Bedienelement und prüft, dass es ganz im Fenster liegt.
    internal static void PruefeErreichbar(Window fenster)
    {
        var elemente = fenster.Sichtbar<Control>()
            .Where(c => c is Button or TextBox or ComboBox && c.TemplatedParent is null).ToList();
        Assert.NotEmpty(elemente);
        foreach (var element in elemente)
        {
            element.BringIntoView();
            Testumgebung.Ruhe();
            var ecke = element.TranslatePoint(default, fenster)!.Value;
            var flaeche = new Rect(ecke, element.Bounds.Size);
            Assert.True(new Rect(fenster.ClientSize).Inflate(0.5).Contains(flaeche),
                $"{element.GetType().Name} {(element as ContentControl)?.Content ?? element.Name}: {flaeche}");
        }
    }
}
