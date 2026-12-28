using System.Net.Sockets;
using System.Text;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using WrAssistent.App.AnsichtModelle;
using WrAssistent.Daten;
using WrAssistent.DeyeLesen;
using WrAssistent.Verbindung;

namespace WrAssistent.App.Schreiben;

// Der geführte Schreibtest. Ohne ihn, nach einem Stopp und vor dem Blick aufs Display schreibt die Seite nichts.
public sealed partial class SchreibenModell
{
    private Testlauf? _test;
    private Geraetestand? _anfang;
    private IReadOnlyList<Aenderung> _aenderungen = [];
    private Aenderung? _zuSehen;

    /// <summary>Der Test läuft und passt zum ausgelesenen Gerät.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(TestFehlt))]
    public partial bool TestLaeuft { get; private set; }

    /// <summary>Hier liesse sich ein Test beginnen.</summary>
    public bool TestFehlt => HatZeilen && !TestLaeuft && GemeinsamerGrund is null && Unvollstaendig is null;

    /// <summary>Was das Display zeigen soll, null wenn nichts zu bestätigen ist.</summary>
    [ObservableProperty]
    public partial string? Displayfrage { get; private set; }

    [ObservableProperty]
    public partial string? Teststopp { get; private set; }

    /// <summary>Was als Nächstes zu tun ist.</summary>
    [ObservableProperty]
    public partial string? Testschritt { get; private set; }

    [ObservableProperty]
    public partial string Teststand { get; private set; } = "";

    /// <summary>Was der letzte Vergleich mit dem Anfang ergab.</summary>
    [ObservableProperty]
    public partial string? Vergleich { get; private set; }

    [ObservableProperty]
    public partial bool VergleichIstGut { get; private set; }

    /// <summary>Wo das Testblatt liegt, oder warum es nicht gespeichert ist.</summary>
    [ObservableProperty]
    public partial string Blattstand { get; private set; } = "";

    private bool TestErlaubt => TestLaeuft && Teststopp is null && _zuSehen is null;

    private bool KannTesten => !Laeuft && !MussNeuAuslesen && _auslesung is not null && Unvollstaendig is null
        && GemeinsamerGrund is null && _haupt.Vorgang is null;

    private bool KannVergleichen => !Laeuft && TestLaeuft && _zuSehen is null && _haupt.Vorgang is null;

    private bool KannSehen => !Laeuft && _haupt.Vorgang is null;

    // Liest den Stand aus der Datenbank. Das Änderungsbuch ist schon gelesen.
    private void LiesTest(IReadOnlyList<Aenderung> alle)
    {
        _aenderungen = alle;
        _test = Testlauf.Lies(_haupt.Dienste.Einstellungen.Lies(Testlauf.Schluessel(_anlage.Id)));
        _anfang = _test is null ? null : _haupt.Dienste.Aenderungen.Stand(_test.AnfangId);
        // Nach einem Gerätetausch gehört der Anfang zu einem anderen Gerät.
        TestLaeuft = _anfang is not null
            && (_auslesung is null || _auslesung.Geraet.Seriennummer == _anfang.Seriennummer);
        var (test, anfang) = TestLaeuft ? (_test, _anfang) : (null, null);
        _zuSehen = test?.OffeneSicht(alle, _haupt.Vorgang?.Eintrag);
        Displayfrage = _zuSehen is { } a ? $"Zeigt das Display bei «{a.Bezeichnung}» jetzt {a.NachherText}?" : null;
        Teststopp = test?.Stoppgrund(alle) is { } grund ? Stopptext(grund, test, anfang!) : null;
        // Was für kein Modell freigegeben ist, gehört nicht zum Test.
        var imTest = Testlauf.Reihenfolge.Where(id => _karte.Freigaben.Any(f => f.SollwertIds.Contains(id))).ToList();
        var bestanden = imTest.Count(id => test?.Stand(id, alle) == Einzelstand.Bestanden);
        Teststand = test is null ? "" : $"{bestanden} von {imTest.Count} Einstellungen bestanden";
        var ende = test?.GueltigesEnde(alle) is { } id ? _haupt.Dienste.Aenderungen.Stand(id) : null;
        var unterschiede = ende is null ? null : Unterschiede(anfang!, ende);
        VergleichIstGut = unterschiede is { Count: 0 };
        Vergleich = unterschiede is null ? null
            : VergleichIstGut ? $"Verglichen am {ende!.Zeit:dd.MM.yyyy, HH:mm}: Alle gelesenen Register stehen wie am Anfang."
            : $"Verglichen am {ende!.Zeit:dd.MM.yyyy, HH:mm}. Anders als am Anfang:\n" + string.Join("\n", unterschiede);
        Testschritt = Teststopp is null && _zuSehen is null ? NaechsterSchritt() : null;
        OnPropertyChanged(nameof(TestFehlt));
        MeldeKnoepfe();
    }

    private IReadOnlyList<string> Unterschiede(Geraetestand anfang, Geraetestand ende) =>
        Testlauf.Unterschiede(anfang.Register, ende.Register, _karte, Feldname);

    private string Feldname(string sollwertId) =>
        Menueorte.Lies(_anlage.Schritte).TryGetValue(sollwertId, out var ort) ? $"{ort.Seite}, {ort.Feld}" : sollwertId;

    // Null, wenn der Anfang diese Einstellung nicht enthält.
    private string? Anfangswert(Geraetestand anfang, string sollwertId) =>
        Rohwerte.Lies(anfang.Register, _karte.Register.First(e => e.Id == sollwertId)) is { } roh
            ? _karte.Register.First(e => e.Id == sollwertId).Text(roh) : null;

    private string Stopptext(string grund, Testlauf test, Geraetestand anfang) =>
        $"{grund} Die App schreibt nichts mehr. Stelle diese Werte am Display wieder wie am Anfang ein:\n"
        + string.Join("\n", test.Eigene(_aenderungen).Select(a => a.SollwertId).Distinct()
            .Select(id => $"{Feldname(id)}: {Anfangswert(anfang, id)}"));

    private string? NaechsterSchritt()
    {
        if (!TestLaeuft)
        {
            return null;
        }

        if (_auslesung is null)
        {
            return "Lies das Gerät aus, um weiterzufahren.";
        }

        // Was begonnen ist, kommt zuerst zu Ende.
        if (Testlauf.Reihenfolge.FirstOrDefault(id => _test!.Stand(id, _aenderungen) == Einzelstand.Geschrieben) is { } begonnen)
        {
            return $"{Feldname(begonnen)}: Schreibe unter «Bisherige Änderungen» den alten Wert zurück.";
        }

        foreach (var id in Testlauf.Reihenfolge)
        {
            var stand = _test!.Stand(id, _aenderungen);
            var eintrag = _karte.Register.First(e => e.Id == id);
            if (stand == Einzelstand.Bestanden
                && Rohwerte.Lies(_anfang!.Register, eintrag) is { } vorher
                && Rohwerte.Lies(_auslesung.Register, eintrag) is { } jetzt && !vorher.SequenceEqual(jetzt))
            {
                return $"{Feldname(id)} ist bestanden. Stelle am Display wieder {eintrag.Text(vorher)} ein, wie am Anfang, und lies das Gerät neu aus.";
            }

            if (stand == Einzelstand.Bestanden || Zeilen.FirstOrDefault(z => z.SollwertId == id) is not { } zeile)
            {
                continue;
            }

            if (zeile.KannSchreiben)
            {
                return $"Als Nächstes {Feldname(id)}: Schreibe {zeile.Neu}.";
            }

            if (zeile.Stimmt)
            {
                return $"Als Nächstes {Feldname(id)}: Stelle am Display einen leicht anderen Wert ein und lies das Gerät neu aus.";
            }
        }

        return "Alles Mögliche ist geprüft. Vergleiche zum Schluss mit dem Anfang und speichere das Testblatt.";
    }

    private string Zeilenstand(string sollwertId) => (TestLaeuft ? _test?.Stand(sollwertId, _aenderungen) : null) switch
    {
        Einzelstand.Bestanden => "Schreibtest bestanden",
        Einzelstand.Geschrieben => "Schreibtest: alter Wert noch zurückzuschreiben",
        _ => "",
    };

    [RelayCommand(CanExecute = nameof(KannTesten))]
    private void BeginneTest() => _haupt.Frage(TestLaeuft ? "Neuen Schreibtest beginnen?" : "Schreibtest beginnen?",
        (TestLaeuft ? "Der bisherige Test zählt danach nicht mehr. Speichere vorher sein Testblatt. " : "")
        + "Die App hält jetzt alle gelesenen Werte als Anfang fest. Vorher sollte erledigt sein: alle Seiten am Display "
        + "fotografiert, kein anderes Programm am Logger, niemand stellt in der Deye Cloud oder am Display etwas um. "
        + "Beginnen schreibt noch nichts auf das Gerät.",
        "Beginnen", () =>
        {
            if (KannTesten)
            {
                Speichere(() =>
                {
                    var stand = Halte(_auslesung!);
                    return Testlauf.Beginne(stand, _haupt.Dienste.Jetzt, _aenderungen);
                });
            }
        });

    private Guid Halte(Auslesung a)
    {
        var stand = new Geraetestand(Guid.NewGuid(), _anlage.Id, _haupt.Dienste.Jetzt, a.Geraet.ModellId!,
            a.Geraet.Seriennummer, a.Geraet.Firmware, a.Register);
        _haupt.Dienste.Aenderungen.Merke(stand);
        return stand.Id;
    }

    private void Speichere(Func<Testlauf> neu)
    {
        try
        {
            _haupt.Dienste.Einstellungen.Setze(Testlauf.Schluessel(_anlage.Id), neu().Text());
        }
        catch (Exception e) when (HauptModell.IstSpeicherfehler(e))
        {
            _haupt.Meldung = $"Der Schreibtest ist nicht gespeichert: {e.Message}";
        }

        if (_auslesung is { } a)
        {
            Zeige(a);
        }
        else
        {
            LiesVerlauf();
        }
    }

    [RelayCommand(CanExecute = nameof(KannSehen))]
    private void DisplayStimmt() => Merke(true);

    [RelayCommand(CanExecute = nameof(KannSehen))]
    private void DisplayStimmtNicht() => _haupt.Frage("Schreibtest stoppen?",
        "Zeigt das Display einen anderen Wert, schreibt die App in diesem Test nichts mehr. Sie nennt dir danach die "
        + "Werte vom Anfang, damit du sie am Display einstellen kannst.", "Stoppen", () => Merke(false));

    private void Merke(bool stimmt)
    {
        if (_zuSehen is { } a && KannSehen)
        {
            Speichere(() => _test!.Mit(new Sicht(a.Id, stimmt, _haupt.Dienste.Jetzt)));
        }
    }

    [RelayCommand(CanExecute = nameof(KannVergleichen))]
    private async Task Vergleiche()
    {
        Taetigkeit = "Liest das Gerät aus und vergleicht mit dem Anfang";
        Ergebnis = null;
        Leere();
        try
        {
            await using var sitzung = await VerbindeAsync();
            if (sitzung is null)
            {
                return;
            }

            var gelesen = await sitzung.LiesAsync(_ende.Token);
            Zeige(gelesen);
            MussNeuAuslesen = false;
            // Mit Lücken oder an einem anderen Gerät sagt der Vergleich nichts.
            if (TestLaeuft && gelesen.Fehler.Count == 0)
            {
                Speichere(() => _test!.MitEnde(Halte(gelesen), _aenderungen));
            }
        }
        catch (OperationCanceledException)
        {
            // Seite verlassen.
        }
        catch (Exception e) when (e is VerbindungsFehler or SocketException || HauptModell.IstSpeicherfehler(e))
        {
            Leere();
            Hilfe = e.Message;
        }
        finally
        {
            Taetigkeit = null;
        }
    }

    [RelayCommand]
    private async Task SpeichereTestblatt()
    {
        if (_test is not { } test || _anfang is not { } anfang || _haupt.Dialoge is not { } dialoge)
        {
            return;
        }

        var ende = test.GueltigesEnde(_aenderungen) is { } id ? _haupt.Dienste.Aenderungen.Stand(id) : null;
        var text = Testblatt.Schreibe(test, anfang, _aenderungen, ende, _karte, Feldname, Anwendung.Version.ToString(3));
        try
        {
            if (await dialoge.SpeichereText("Testblatt speichern", $"Schreibtest {anfang.Zeit:yyyy-MM-dd HHmm}.txt") is { } pfad)
            {
                await Task.Run(() => Dateiablage.Schreibe(pfad, strom => strom.Write(Encoding.UTF8.GetBytes(text))));
                Blattstand = $"Gespeichert als «{Path.GetFileName(pfad)}».";
            }
        }
        catch (Exception e)
        {
            Blattstand = $"Nicht gespeichert: {e.Message}";
        }
    }
}
