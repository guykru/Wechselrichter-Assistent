using WrAssistent.Daten;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using WrAssistent.App.AnsichtModelle;
using WrAssistent.Deye;

namespace WrAssistent.App.Tests;

public sealed class StartTests : IDisposable
{
    private readonly string _ordner = Directory.CreateTempSubdirectory("wr-start-").FullName;

    private string Pfad => Path.Combine(_ordner, "daten.db");

    public void Dispose() => Directory.Delete(_ordner, recursive: true);

    [AvaloniaFact]
    public void Unlesbare_Datenbank_zeigt_eine_Seite()
    {
        File.WriteAllText(Pfad, "Das ist keine Datenbank, sondern irgendein Text.");
        var fenster = new Hauptfenster(() => Anwendungsstart.Starte(Pfad, Registrierung.Standard()));
        fenster.Show();
        Assert.Contains("Die Daten lassen sich nicht lesen", fenster.Texte());

        // Ist die Ursache behoben, geht es ohne Neustart weiter.
        File.Delete(Pfad);
        fenster.Finde<Button>("Nochmals").RaiseEvent(new(Button.ClickEvent));
        Testumgebung.Ruhe();

        Assert.Contains("Erfasse deine erste Anlage", fenster.Texte());
        fenster.Close();
    }

    [Fact]
    public void Gescheiterte_Umstellung_beruhigt_und_nennt_die_Kopie()
    {
        var fehler = StartfehlerModell.Aus(new UmstellungFehler("Technisch", "/ordner/vor-umstellung",
            new IOException("disk full")), "daten.db");

        Assert.Equal("Deine Daten sind noch im alten Stand", fehler.Titel);
        Assert.Contains("unverändert", fehler.Text);
        Assert.Contains("«/ordner/vor-umstellung»", fehler.Text);
        Assert.Contains("Technisch", fehler.Einzelheiten);
        Assert.Null(fehler.Rettung);
        Assert.DoesNotContain("Kopie", StartfehlerModell.Aus(new UmstellungFehler("x", null, new IOException()), "daten.db").Text);
    }

    [Theory]
    [InlineData(10)]
    [InlineData(13)]
    public void Volle_Festplatte_nennt_den_Platz(int code)
    {
        var fehler = StartfehlerModell.Aus(new Microsoft.Data.Sqlite.SqliteException("disk I/O error", code), "daten.db");

        Assert.Contains("fehlt Platz", fehler.Text);
        Assert.Null(fehler.Rettung);
    }

    [Fact]
    public void Neuere_Datenbank_verlangt_die_neue_App()
    {
        using (var dienste = ((HauptModell)Anwendungsstart.Starte(Pfad, Registrierung.Standard())).Dienste)
        {
        }

        // Die Schemaversion steht im Dateikopf ab Byte 60.
        var daten = File.ReadAllBytes(Pfad);
        daten[63] = 99;
        File.WriteAllBytes(Pfad, daten);

        var fehler = Assert.IsType<StartfehlerModell>(Anwendungsstart.Starte(Pfad, Registrierung.Standard()));

        Assert.Equal("Diese App ist zu alt für deine Daten", fehler.Titel);
        // Die Daten sind heil, ein altes Backup würde sie nur ersetzen.
        Assert.Null(fehler.Rettung);
        Assert.Equal(daten, File.ReadAllBytes(Pfad));
    }

    // Der Kopf der Datei ist heil, der Schaden zeigt sich erst beim Lesen der Anlagen.
    [Fact]
    public void Schaden_mitten_in_der_Datei_bietet_das_Backup_an()
    {
        using (((HauptModell)Anwendungsstart.Starte(Pfad, Registrierung.Standard())).Dienste)
        {
        }

        Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
        var daten = File.ReadAllBytes(Pfad);
        Array.Fill(daten, (byte)0xA5, 4096, daten.Length - 4096);
        File.WriteAllBytes(Pfad, daten);

        var fehler = Assert.IsType<StartfehlerModell>(Anwendungsstart.Starte(Pfad, Registrierung.Standard()));

        Assert.Equal("Die Daten lassen sich nicht lesen", fehler.Titel);
        Assert.NotNull(fehler.Rettung);
    }

    [Fact]
    public void Defekte_Regeln_und_fremde_Fehler_zeigen_eine_Seite()
    {
        var regeln = Anwendungsstart.Starte(Pfad, Registrierung.Standard(),
            () => throw new RegelFehler("batterie.ladestrom", "Die Quelle fehlt."));
        var fremd = Anwendungsstart.Starte(Pfad, Registrierung.Standard(),
            () => throw new InvalidOperationException("Unerwartet"));

        Assert.Equal("Die Regeln lassen sich nicht laden", Assert.IsType<StartfehlerModell>(regeln).Titel);
        Assert.Equal("Die App kann nicht starten", Assert.IsType<StartfehlerModell>(fremd).Titel);
    }

    [Fact]
    public void Nur_eine_Instanz()
    {
        var name = $"wr-test-{Guid.NewGuid():N}";

        // Eine Sperre gehört ihrem Thread, der zweite Start kommt darum aus einem anderen.
        bool ZweiterStart()
        {
            var bekommen = false;
            var faden = new Thread(() =>
            {
                using var zweite = Einzelinstanz.Beanspruche(name);
                bekommen = zweite is not null;
            });
            faden.Start();
            faden.Join();
            return bekommen;
        }

        using (Einzelinstanz.Beanspruche(name))
        {
            Assert.False(ZweiterStart());
        }

        Assert.True(ZweiterStart());
    }
}
