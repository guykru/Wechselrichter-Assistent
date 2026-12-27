using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using WrAssistent.Cloud;
using WrAssistent.Daten;
using WrAssistent.Kern;

namespace WrAssistent.App.AnsichtModelle;

/// <summary>Das Konto bei einem der beiden Anbieter: anmelden, Anlagen abrufen, auswählen und übernehmen.</summary>
public sealed partial class Cloudkonto : ObservableObject, IDisposable
{
    private readonly HauptModell _haupt;
    private readonly ICloudzugang _zugang;

    // Wer die Seite verlässt, bricht ab. Danach wird nichts mehr gespeichert.
    private readonly CancellationTokenSource _ende = new();
    private Cloudsitzung? _sitzung;

    public Cloudkonto(HauptModell haupt, ICloudzugang zugang)
    {
        _haupt = haupt;
        _zugang = zugang;
        if (Ablage.Lies(zugang.Anbieter) is { } konto)
        {
            (AppId, AppSecret, Benutzer) = (konto.AppId, konto.AppSecret, konto.Benutzer);
            _sitzung = konto.Sitzung is { } s && s.Ablauf > haupt.Dienste.Jetzt ? s : null;
            IstAngemeldet = _sitzung is not null;
            Fehler = IstAngemeldet ? null : $"Die Anmeldung bei {Name} ist abgelaufen. Gib das Passwort nochmals ein.";
        }

        BaueZeilen();
    }

    private Cloudablage Ablage => _haupt.Dienste.Cloud;

    public string Name => _zugang.Anbieter == Cloudanbieter.Deye ? "Deye Cloud" : "Solarman";

    /// <summary>Woher AppId und AppSecret kommen.</summary>
    public string Herkunft => _zugang.Anbieter == Cloudanbieter.Deye
        ? "AppId und AppSecret bekommst du unter developer.deyecloud.com/app, mit einer neuen «Application»."
        : "AppId und AppSecret schickt dir der Support von Solarman, wenn du einen API-Zugang verlangst. Für Geschäftskonten kostet er etwas.";

    // Anmelden

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ZeigtAnmeldung), nameof(Firmenname))]
    public partial bool IstAngemeldet { get; private set; }

    public bool ZeigtAnmeldung => !IstAngemeldet;

    [ObservableProperty]
    public partial string AppId { get; set; } = "";

    [ObservableProperty]
    public partial string AppSecret { get; set; } = "";

    [ObservableProperty]
    public partial string Benutzer { get; set; } = "";

    [ObservableProperty]
    public partial string Passwort { get; set; } = "";

    /// <summary>Nur gefüllt, wenn der Benutzer zu mehreren Firmen gehört.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HatFirmenwahl))]
    public partial IReadOnlyList<Cloudfirma> Firmen { get; private set; } = [];

    public bool HatFirmenwahl => Firmen.Count > 0;

    [ObservableProperty]
    public partial Cloudfirma? Firma { get; set; }

    public string Firmenname => _sitzung?.Firma?.Name ?? "Privates Konto, ohne Firma";

    [ObservableProperty]
    public partial string? Fehler { get; private set; }

    [ObservableProperty]
    public partial string? Hinweis { get; private set; }

    /// <summary>Was gerade läuft, null in Ruhe.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IstBereit))]
    public partial string? Arbeit { get; private set; }

    public bool IstBereit => Arbeit is null;

    // Eine andere Anmeldung kann zu anderen Firmen gehören.
    partial void OnAppIdChanged(string value) => Firmen = [];

    partial void OnBenutzerChanged(string value) => Firmen = [];

    [RelayCommand]
    private Task Anmelden()
    {
        var fehlt = new[]
        {
            (AppId, "AppId"), (AppSecret, "AppSecret"), (Benutzer, "E-Mail oder Benutzername"), (Passwort, "Passwort"),
        }.Where(f => string.IsNullOrWhiteSpace(f.Item1)).Select(f => f.Item2).ToList();
        if (fehlt.Count > 0 || (HatFirmenwahl && Firma is null))
        {
            Fehler = fehlt.Count > 0 ? $"Es fehlt noch: {string.Join(", ", fehlt)}." : "Wähle zuerst die Firma.";
            return Task.CompletedTask;
        }

        return Versuche($"Anmelden bei {Name} …", async () =>
        {
            // Das Passwort bleibt, wie es ist: Ein Leerzeichen am Rand kann dazugehören.
            var anmeldung = new Cloudanmeldung(AppId.Trim(), AppSecret.Trim(), Benutzer.Trim(), Passwort);
            var antwort = await _zugang.MeldeAn(anmeldung, HatFirmenwahl ? Firma : null, _ende.Token);
            _ende.Token.ThrowIfCancellationRequested();
            if (antwort.Sitzung is not { } sitzung)
            {
                Firmen = antwort.Firmen;
                Firma = null;
                Hinweis = "Dein Konto gehört zu mehreren Firmen. Wähle eine und melde dich nochmals an.";
                return;
            }

            _sitzung = sitzung;
            var gemerkt = Ablage.Merke(_zugang.Anbieter,
                new Cloudkontodaten(anmeldung.AppId, anmeldung.AppSecret, anmeldung.Benutzer, sitzung));
            (AppId, AppSecret, Benutzer, Passwort) = (anmeldung.AppId, anmeldung.AppSecret, anmeldung.Benutzer, "");
            Firmen = [];
            IstAngemeldet = true;
            await HoleAnlagen();
            Hinweis = string.Join(" ", new[]
            {
                sitzung.Firma is null ? "Dieses Konto gehört zu keiner Firma. Du siehst nur private Anlagen." : null,
                gemerkt ? null : "Auf diesem Computer gilt die Anmeldung nur, bis du die App schliesst.",
            }.OfType<string>()) is { Length: > 0 } t ? t : null;
        });
    }

    [RelayCommand]
    private void Abmelden() => _haupt.Frage($"Von {Name} abmelden?",
        "Die App vergisst AppId, AppSecret und Anmeldung. Übernommene Kunden und Anlagen bleiben.", "Abmelden", () =>
        {
            Ablage.Merke(_zugang.Anbieter, null);
            _sitzung = null;
            (AppId, AppSecret, Benutzer, Passwort, Fehler, Hinweis) = ("", "", "", "", null, null);
            IstAngemeldet = false;
            BaueZeilen();
        });

    // Anlagen

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HatZeilen), nameof(HatNeue))]
    public partial IReadOnlyList<Cloudzeile> Zeilen { get; private set; } = [];

    public bool HatZeilen => Zeilen.Count > 0;

    public bool HatNeue => Zeilen.Any(z => !z.IstInApp);

    [ObservableProperty]
    public partial string Listenstand { get; private set; } = "";

    public string AlleText => Zeilen.All(z => z.IstInApp || z.Gewaehlt) ? "Keine auswählen" : "Alle auswählen";

    public string UebernehmenText => Zeilen.Count(z => z.Gewaehlt) switch
    {
        0 => "Übernehmen",
        1 => "1 Anlage übernehmen",
        var n => $"{n} Anlagen übernehmen",
    };

    public bool KannUebernehmen => Zeilen.Any(z => z.Gewaehlt);

    public void Dispose() => _ende.Cancel();

    [RelayCommand]
    private Task Abrufen() => Versuche($"Anlagen von {Name} abrufen …", HoleAnlagen);

    [RelayCommand]
    private void AlleWaehlen()
    {
        var waehlen = Zeilen.Any(z => !z.IstInApp && !z.Gewaehlt);
        foreach (var zeile in Zeilen.Where(z => !z.IstInApp))
        {
            zeile.Gewaehlt = waehlen;
        }
    }

    [RelayCommand(CanExecute = nameof(KannUebernehmen))]
    private Task Uebernehmen()
    {
        var gewaehlt = Zeilen.Where(z => z.Gewaehlt).ToList();
        if (gewaehlt.FirstOrDefault(z => z.ZeigtName && string.IsNullOrWhiteSpace(z.KundenName)) is { } ohne)
        {
            Fehler = $"Bei «{ohne.Name}» fehlt der Name des neuen Kunden.";
            return Task.CompletedTask;
        }

        return Versuche("Seriennummern abrufen …", async () =>
        {
            // Zuerst alles abfragen, dann alles speichern: Reisst die Verbindung ab, bleibt nichts Halbes zurück.
            var geraete = new List<(Cloudzeile Zeile, IReadOnlyList<string> Nummern)>();
            foreach (var zeile in gewaehlt)
            {
                Arbeit = $"Seriennummern abrufen, {geraete.Count + 1} von {gewaehlt.Count} …";
                geraete.Add((zeile, await _zugang.Wechselrichter(_sitzung!, zeile.Anlage.Id, _ende.Token)));
            }

            _ende.Token.ThrowIfCancellationRequested();
            var (liste, meldung) = Baue(geraete);
            _haupt.Dienste.CloudAnlagen.Uebernimm(liste);
            _haupt.OeffneBereich(BereichId.Cloud);
            _haupt.MeldeErfolg(meldung);
        });
    }

    private (List<Clouduebernahme> Liste, string Meldung) Baue(
        IEnumerable<(Cloudzeile Zeile, IReadOnlyList<string> Nummern)> geraete)
    {
        // Die Seriennummer des Wechselrichters gehört zu genau einem Gerät.
        var bekannt = new Dictionary<string, Guid>(StringComparer.OrdinalIgnoreCase);
        foreach (var a in _haupt.Anlagen.Select(z => z.Anlage).Where(a => a.Seriennummer.Trim().Length > 0))
        {
            bekannt.TryAdd(a.Seriennummer.Trim(), a.Id);
        }

        var kunden = new Dictionary<(string Name, string Telefon), Kunde>();
        var liste = new List<Clouduebernahme>();
        var mehrere = new List<string>();
        foreach (var (zeile, nummern) in geraete)
        {
            var a = zeile.Anlage;
            var cloud = new Cloudnummer(_zugang.Anbieter.ToString(), a.Id);
            if (nummern.FirstOrDefault(bekannt.ContainsKey) is { } schonDa)
            {
                liste.Add(new Clouduebernahme(cloud, bekannt[schonDa]));
                continue;
            }

            Kunde? neuer = null;
            if (zeile.Kunde?.Id is null)
            {
                var name = zeile.KundenName.Trim();
                var schluessel = (name.ToUpperInvariant(), a.Telefon);
                if (!kunden.TryGetValue(schluessel, out neuer))
                {
                    neuer = new Kunde(Guid.NewGuid(), name, a.Adresse, a.Telefon, "", "");
                    kunden.Add(schluessel, neuer);
                }
            }

            // Modell und Batterie nennt die Cloud nicht. Geraten wären die Sollwerte falsch.
            var anlage = new Anlage(Guid.NewGuid(), a.Name, a.Adresse, Anlagenart.Bestand, Auswahl.Leer, "",
                nummern.Count == 1 ? nummern[0] : "", "", _haupt.Dienste.Jetzt);
            liste.Add(new Clouduebernahme(cloud, anlage.Id, anlage, neuer, neuer?.Id ?? zeile.Kunde!.Id!.Value));
            foreach (var nummer in nummern)
            {
                bekannt.TryAdd(nummer, anlage.Id);
            }

            if (nummern.Count > 1)
            {
                mehrere.Add($"«{a.Name}»");
            }
        }

        var neue = liste.Count(u => u.Neu is not null);
        var verknuepft = liste.Count - neue;
        var saetze = new List<string>();
        if (neue > 0)
        {
            saetze.Add($"{Anlagen(neue)} übernommen, {kunden.Count switch { 0 => "kein neuer Kunde", 1 => "1 neuer Kunde", var n => $"{n} neue Kunden" }}. "
                + "Wähle bei jeder noch Leistung und Batterie, die nennt die Cloud nicht.");
        }

        if (verknuepft > 0)
        {
            saetze.Add($"{Anlagen(verknuepft)} mit bekannter Seriennummer verknüpft, ohne etwas daran zu ändern.");
        }

        if (mehrere.Count > 0)
        {
            saetze.Add($"Mehrere Wechselrichter bei {string.Join(", ", mehrere)}: Trage dort die Seriennummer selbst ein.");
        }

        return (liste, string.Join(" ", saetze));

        static string Anlagen(int n) => n == 1 ? "1 Anlage" : $"{n} Anlagen";
    }

    private async Task HoleAnlagen()
    {
        var anlagen = await _zugang.Anlagen(_sitzung!, _ende.Token);
        _ende.Token.ThrowIfCancellationRequested();
        Ablage.Listen[_zugang.Anbieter] = new Cloudliste(anlagen, _haupt.Dienste.Jetzt);
        BaueZeilen();
    }

    private void BaueZeilen()
    {
        var liste = Ablage.Listen.GetValueOrDefault(_zugang.Anbieter);
        var zuordnung = _haupt.Dienste.CloudAnlagen.Zuordnung();
        IReadOnlyList<Kundenwahl> kunden =
            [new Kundenwahl(null, "Neuer Kunde"), .. _haupt.Kunden.Select(k => new Kundenwahl(k.Id, k.Name, k.Zusatz))];
        Zeilen =
        [
            .. (liste?.Anlagen ?? []).OrderBy(a => a.Name, StringComparer.CurrentCulture).Select(a =>
            {
                var oeffne = zuordnung.TryGetValue(new Cloudnummer(_zugang.Anbieter.ToString(), a.Id), out var id)
                    ? new RelayCommand(() => _haupt.OeffneAnlage(id)) : null;
                return new Cloudzeile(a, _haupt.Dienste.Uhr.LocalTimeZone, oeffne, kunden, MeldeAuswahl);
            }),
        ];
        Listenstand = liste is null ? "Noch nicht abgerufen"
            : $"{(liste.Anlagen.Count == 1 ? "1 Anlage" : $"{liste.Anlagen.Count} Anlagen")}, abgerufen am "
                + liste.Zeit.ToString("dd.MM.yyyy 'um' HH:mm", CultureInfo.InvariantCulture);
        MeldeAuswahl();
    }

    private void MeldeAuswahl()
    {
        OnPropertyChanged(nameof(AlleText));
        OnPropertyChanged(nameof(UebernehmenText));
        UebernehmenCommand.NotifyCanExecuteChanged();
    }

    private async Task Versuche(string was, Func<Task> arbeit)
    {
        if (!IstBereit)
        {
            return;
        }

        (Fehler, Hinweis, Arbeit) = (null, null, was);
        try
        {
            await arbeit();
        }
        catch (OperationCanceledException) when (_ende.IsCancellationRequested)
        {
            // Die Seite ist zu.
        }
        catch (CloudFehler e)
        {
            Fehler = e.Message;
            if (e.NeuAnmelden && IstAngemeldet)
            {
                VergissSitzung();
            }
        }
        catch (Exception e) when (HauptModell.IstSpeicherfehler(e))
        {
            Fehler = $"Es ist nichts gespeichert: {e.Message}";
        }
        finally
        {
            Arbeit = null;
        }
    }

    // AppId, AppSecret und Benutzer bleiben, es fehlt nur das Passwort.
    private void VergissSitzung()
    {
        _sitzung = null;
        IstAngemeldet = false;
        if (Ablage.Lies(_zugang.Anbieter) is { } konto)
        {
            Ablage.Merke(_zugang.Anbieter, konto with { Sitzung = null });
        }
    }
}
