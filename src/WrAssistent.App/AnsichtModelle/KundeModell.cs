using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using WrAssistent.Daten;

namespace WrAssistent.App.AnsichtModelle;

/// <summary>Eine Angabe zum Kontakt, die eingetragen ist.</summary>
public sealed record Kontaktzeile(string Name, string Wert);

/// <summary>Eine Anlage auf der Kundenseite.</summary>
public sealed record Kundenanlage(Anlagenzeile Zeile, Zuordnung Zuordnung)
{
    public string WeiterText => Zeile.WeiterText;

    public IRelayCommand WeiterCommand => Zeile.WeiterCommand;
}

/// <summary>
/// Die Seite eines Kunden: Kontakt, Anlagen und Verlauf. Ein neuer Kunde entsteht erst, wenn er einen Namen hat.
/// </summary>
public sealed partial class KundeModell : ObservableObject, IUngespeichert, IMitEingaben, IDisposable
{
    private readonly HauptModell _haupt;
    private readonly Dienste _dienste;
    private readonly Pdfansicht _pdf;
    private Kunde _gespeichert;
    private bool _bereit;
    private bool _getippt;
    private bool _geschlossen;
    private IReadOnlyList<Verlaufszeile> _alles = [];
    private string _art = "alles";

    /// <param name="kunde">Null: ein neuer Kunde.</param>
    public KundeModell(HauptModell haupt, Kunde? kunde, bool bearbeiten = false)
    {
        _haupt = haupt;
        _dienste = haupt.Dienste;
        _pdf = new Pdfansicht(_dienste);
        _gespeichert = kunde ?? new Kunde(Guid.NewGuid(), "", "", "", "", "");
        IstGespeichert = kunde is not null;
        Bearbeitet = bearbeiten || kunde is null;
        Name = _gespeichert.Name;
        Adresse = _gespeichert.Adresse;
        Telefon = _gespeichert.Telefon;
        Email = _gespeichert.Email;
        Notiz = _gespeichert.Notiz;
        Anlagen =
        [
            .. haupt.Anlagen.Where(z => z.Kunde?.Id == _gespeichert.Id)
                .Select(z => new Kundenanlage(z, new Zuordnung(haupt, z))),
        ];
        BesuchAnlagen = [new Kundenwahl(null, "Keine bestimmte"), .. Anlagen.Select(a => new Kundenwahl(a.Zeile.Anlage.Id, a.Zeile.Name, a.Zeile.Ort))];
        Arten =
        [
            new NavigationsEintrag("alles", "Alles", ZeigeArt) { IstAktiv = true },
            new NavigationsEintrag("pdf", "Protokolle", ZeigeArt),
            new NavigationsEintrag("foto", "Fotos", ZeigeArt),
        ];
        Erinnerungen = new Erinnerungsliste(haupt, _gespeichert.Id, LiesVerlauf);
        if (IstGespeichert)
        {
            Erinnerungen.Lies();
        }

        LiesVerlauf();
        _bereit = true;
    }

    public Guid Id => _gespeichert.Id;

    // Kontakt

    public string Titel => IstGespeichert ? _gespeichert.Name : "Neuer Kunde";

    /// <summary>Der Kunde steht in der Datenbank. Erst dann gibt es Anlagen und Verlauf.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Titel))]
    public partial bool IstGespeichert { get; private set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(BearbeitenText), nameof(HatKeinenKontakt))]
    public partial bool Bearbeitet { get; private set; }

    public string BearbeitenText => Bearbeitet ? "Fertig" : "Bearbeiten";

    [ObservableProperty]
    public partial string Name { get; set; }

    [ObservableProperty]
    public partial string? NameFehler { get; private set; }

    [ObservableProperty]
    public partial string Adresse { get; set; }

    [ObservableProperty]
    public partial string Telefon { get; set; }

    [ObservableProperty]
    public partial string Email { get; set; }

    [ObservableProperty]
    public partial string Notiz { get; set; }

    [ObservableProperty]
    public partial string? Fehler { get; private set; }

    public IReadOnlyList<Kontaktzeile> Kontakt =>
    [
        .. new Kontaktzeile[]
        {
            new("Adresse", _gespeichert.Adresse), new("Telefon", _gespeichert.Telefon),
            new("E-Mail", _gespeichert.Email), new("Notiz", _gespeichert.Notiz),
        }.Where(k => k.Wert.Length > 0),
    ];

    public bool HatKeinenKontakt => !Bearbeitet && Kontakt.Count == 0;

    // Anlagen

    public IReadOnlyList<Kundenanlage> Anlagen { get; }

    public string AnlagenTitel => Kundengruppe.Anzahl(Anlagen.Count);

    // Verlauf

    public IReadOnlyList<NavigationsEintrag> Arten { get; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(VerlaufIstLeer))]
    public partial IReadOnlyList<Verlaufszeile> Verlauf { get; private set; } = [];

    public bool VerlaufIstLeer => Verlauf.Count == 0;

    [ObservableProperty]
    public partial string? Verlaufsfehler { get; private set; }

    // Erinnerungen

    /// <summary>Woran der Installateur bei diesem Kunden wieder denken will.</summary>
    public Erinnerungsliste Erinnerungen { get; }

    // Besuch

    [ObservableProperty]
    public partial bool NotiertBesuch { get; private set; }

    [ObservableProperty]
    public partial string BesuchDatum { get; set; } = "";

    [ObservableProperty]
    public partial string BesuchText { get; set; } = "";

    public IReadOnlyList<Kundenwahl> BesuchAnlagen { get; }

    [ObservableProperty]
    public partial Kundenwahl? BesuchAnlage { get; set; }

    [ObservableProperty]
    public partial string? BesuchFehler { get; private set; }

    public string? Ungespeichert =>
        Fehler is not null ? "Die letzte Änderung am Kontakt liess sich nicht speichern."
        : NameFehler is not null && IstGespeichert ? $"Der Name fehlt. Gespeichert bleibt «{_gespeichert.Name}»."
        : NameFehler is not null || (!IstGespeichert && HatEingaben) ? "Der Name fehlt. Ohne Namen ist der Kunde nicht gespeichert."
        : _getippt ? "Die letzte Eingabe ist noch nicht gespeichert."
        : NotiertBesuch && !string.IsNullOrWhiteSpace(BesuchText) ? "Der Besuch ist noch nicht gespeichert."
        : Erinnerungen.HatEingabe ? "Die Erinnerung ist noch nicht gespeichert."
        : null;

    private bool HatEingaben =>
        new[] { Name, Adresse, Telefon, Email, Notiz }.Any(t => !string.IsNullOrWhiteSpace(t));

    public void UebernimmEingaben()
    {
        if (_getippt)
        {
            Uebernimm();
        }
    }

    public void Dispose()
    {
        _geschlossen = true;
        foreach (var foto in _alles.SelectMany(z => z.Fotos))
        {
            foto.Kachel.Raeume();
        }
    }

    partial void OnNameChanged(string value) => Tippe();

    partial void OnAdresseChanged(string value) => Tippe();

    partial void OnTelefonChanged(string value) => Tippe();

    partial void OnEmailChanged(string value) => Tippe();

    partial void OnNotizChanged(string value) => Tippe();

    private void Tippe()
    {
        if (_bereit)
        {
            _getippt = true;
            NameFehler = null;
        }
    }

    private void Uebernimm()
    {
        var fehlt = string.IsNullOrWhiteSpace(Name);
        if (fehlt && !IstGespeichert && !HatEingaben)
        {
            _getippt = false;
            return;
        }

        NameFehler = fehlt ? "Der Kunde braucht einen Namen." : null;
        if (fehlt && !IstGespeichert)
        {
            return;
        }

        var neu = _gespeichert with
        {
            Name = fehlt ? _gespeichert.Name : Name.Trim(), Adresse = Adresse.Trim(), Telefon = Telefon.Trim(),
            Email = Email.Trim(), Notiz = Notiz.Trim(),
        };
        try
        {
            if (neu != _gespeichert)
            {
                _dienste.Kunden.Speichere(neu);
                _gespeichert = neu;
            }

            IstGespeichert = true;
            Fehler = null;
            _getippt = false;
        }
        catch (Exception e) when (HauptModell.IstSpeicherfehler(e))
        {
            Fehler = $"Nicht gespeichert: {e.Message}";
        }

        OnPropertyChanged(nameof(Titel));
        OnPropertyChanged(nameof(Kontakt));
        OnPropertyChanged(nameof(HatKeinenKontakt));
    }

    [RelayCommand]
    private void Bearbeiten()
    {
        if (!Bearbeitet)
        {
            Bearbeitet = true;
            return;
        }

        _getippt = true;
        Uebernimm();
        if (!IstGespeichert && NameFehler is null && Fehler is null)
        {
            NameFehler = "Der Kunde braucht einen Namen.";
        }

        Bearbeitet = NameFehler is not null || Fehler is not null;
    }

    [RelayCommand]
    private void AlleKunden() => _haupt.OeffneBereich(BereichId.Anlagen);

    [RelayCommand]
    private void NeueAnlage() => _haupt.NeueAnlageFuer(_gespeichert);

    [RelayCommand]
    private void Loesche() => _haupt.Frage($"«{_gespeichert.Name}» löschen?",
        (Anlagen.Count == 0 ? "Kontakt, Verlauf und Erinnerungen werden gelöscht."
            : $"Kontakt und {Kundengruppe.Anzahl(Anlagen.Count)} mit Einstellungen, Fotos, Verlauf und Erinnerungen werden gelöscht.")
        + " Das lässt sich nicht rückgängig machen. " + HauptModell.BleibtNochStehen,
        "Kunde löschen", () => _haupt.LoescheKunde(_gespeichert));

    [RelayCommand]
    private void BesuchNotieren()
    {
        NotiertBesuch = !NotiertBesuch;
        BesuchFehler = null;
        if (NotiertBesuch)
        {
            BesuchDatum = _dienste.Jetzt.ToString("dd.MM.yyyy", CultureInfo.InvariantCulture);
            // Bei einer einzigen Anlage ist es klar. Sonst soll niemand aus Versehen die falsche nehmen.
            BesuchAnlage = BesuchAnlagen.Count == 2 ? BesuchAnlagen[1] : BesuchAnlagen[0];
        }
    }

    [RelayCommand]
    private void BesuchSpeichern()
    {
        if (!DateTime.TryParseExact(BesuchDatum.Trim(), ["d.M.yyyy", "d.M.yy"], CultureInfo.InvariantCulture,
                DateTimeStyles.None, out var tag))
        {
            BesuchFehler = "Schreibe das Datum so: 26.12.2026.";
            return;
        }

        if (string.IsNullOrWhiteSpace(BesuchText))
        {
            BesuchFehler = "Schreibe kurz, was du gemacht hast.";
            return;
        }

        // Heute mit der Uhrzeit, damit mehrere Besuche in der richtigen Reihenfolge stehen. Sonst Mittag.
        var jetzt = _dienste.Jetzt;
        var zeit = tag == jetzt.Date ? jetzt : MitOffset(tag.AddHours(12));
        try
        {
            _dienste.Verlauf.NotiereBesuch(Id, BesuchAnlage?.Id, zeit, BesuchText.Trim());
            BesuchFehler = null;
            BesuchText = "";
            NotiertBesuch = false;
            LiesVerlauf();
            Arten[0].OeffneCommand.Execute(null);
        }
        catch (Exception e) when (HauptModell.IstSpeicherfehler(e))
        {
            BesuchFehler = $"Nicht gespeichert: {e.Message}";
        }
    }

    private DateTimeOffset MitOffset(DateTime lokal) => new(lokal, _dienste.Uhr.LocalTimeZone.GetUtcOffset(lokal));

    private void ZeigeArt(string art)
    {
        _art = art;
        foreach (var eintrag in Arten)
        {
            eintrag.IstAktiv = eintrag.Id == art;
        }

        Verlauf = [.. _alles.Where(z => art switch { "pdf" => z.HatPdf, "foto" => z.HatFotos, _ => true })];
    }

    private void LiesVerlauf()
    {
        var alt = _alles;
        _alles = IstGespeichert
            ? Verlaufszeile.Baue(_dienste, Id, [.. Anlagen.Select(a => a.Zeile)], OeffnePdf, FrageLoeschen,
                FrageLoeschen)
            : [];
        ZeigeArt(_art);
        foreach (var foto in alt.SelectMany(z => z.Fotos))
        {
            foto.Kachel.Raeume();
        }

        foreach (var foto in _alles.SelectMany(z => z.Fotos))
        {
            var geladenFuer = _alles;
            _ = Fotoliste.LadeBild(_dienste.Fotos, foto.Kachel, () => !_geschlossen && geladenFuer == _alles);
        }
    }

    private async Task OeffnePdf(Verlaufseintrag eintrag)
    {
        Verlaufsfehler = null;
        if (_haupt.Dialoge is { } dialoge)
        {
            Verlaufsfehler = await _pdf.Oeffne(eintrag, dialoge);
        }
    }

    private void FrageLoeschen(Erinnerung erledigt) => _haupt.Frage("Erinnerung löschen?",
        "Der Eintrag verschwindet aus dem Verlauf und lässt sich danach nicht zurückholen.", "Erinnerung löschen", () =>
        {
            try
            {
                _dienste.Erinnerungen.Loesche(erledigt.Id);
                Verlaufsfehler = null;
                LiesVerlauf();
            }
            catch (Exception e) when (HauptModell.IstSpeicherfehler(e))
            {
                Verlaufsfehler = $"Nicht gelöscht: {e.Message}";
            }
        });

    private void FrageLoeschen(Verlaufseintrag eintrag) => _haupt.Frage(
        eintrag.Art == Verlaufsart.Besuch ? "Besuch löschen?" : $"{Verlaufszeile.Name(eintrag.Art)} löschen?",
        eintrag.Art == Verlaufsart.Besuch ? "Die Notiz lässt sich danach nicht zurückholen."
            : "Das PDF verschwindet aus der App. Die Anlage und ihre Werte bleiben. " + HauptModell.BleibtNochStehen,
        eintrag.Art == Verlaufsart.Besuch ? "Besuch löschen" : "PDF löschen", () =>
        {
            try
            {
                _dienste.Verlauf.Loesche(eintrag.Id);
                Verlaufsfehler = _pdf.Raeume() ? null : Pdfansicht.NochOffen;
                LiesVerlauf();
            }
            catch (Exception e) when (HauptModell.IstSpeicherfehler(e))
            {
                Verlaufsfehler = $"Nicht gelöscht: {e.Message}";
            }
        });
}
