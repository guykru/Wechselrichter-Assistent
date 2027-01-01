using System.Collections.ObjectModel;
using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using WrAssistent.Daten;
using WrAssistent.Kern;
using WrAssistent.Protokoll;

namespace WrAssistent.App.AnsichtModelle;

/// <summary>Ein Knopf in einer Auswahl, etwa ein Gerätemodell.</summary>
public sealed partial class Wahl(string id, string titel, string untertitel, Action<string> gewaehlt)
    : ObservableObject
{
    public string Id { get; } = id;

    public string Titel { get; } = titel;

    public string Untertitel { get; } = untertitel;

    public string Name => $"{Titel} {Untertitel}".Trim();

    [ObservableProperty]
    public partial bool Gewaehlt { get; set; }

    partial void OnGewaehltChanged(bool value)
    {
        if (value)
        {
            gewaehlt(Id);
        }
    }
}

/// <summary>
/// Eine Anlage mit Eckdaten und den Sollwerten dazu. Eine Auswahl ist sofort gespeichert, Text und Zahlen mit
/// <see cref="UebernimmEingaben"/>. Von einer ungültigen Eingabe bleibt der letzte gültige Wert stehen, und
/// das Feld sagt warum.
/// </summary>
public sealed partial class AnlageModell : ObservableObject, IUngespeichert, IMitEingaben, IDisposable
{
    public const int MaxModule = 32;
    private const int MaxWp = 1_000_000;

    /// <summary>Steht für «Anderes Modell». Keine Regel kennt diese Id.</summary>
    public const string AnderesModell = "anderes";

    private readonly HauptModell _haupt;
    private readonly Dienste _dienste;
    private readonly Nachpruefung _nachpruefung;

    // Beim Wechsel zwischen Niedervolt und Hochvolt und zurück bleibt die Batteriewahl erhalten.
    private readonly Dictionary<Batterieart, string> _letzteBatterie = [];

    private Anlage _gespeichert;
    private Sollwertsatz _satz;
    private IReadOnlyDictionary<string, Schrittstand> _staende;
    private IReadOnlyList<Schritt> _betroffen = [];
    private string _modellId;
    private string _batterieId;
    private bool _bereit;
    private bool _geschlossen;
    private bool _getippt;

    public AnlageModell(HauptModell haupt, Anlage anlage)
    {
        _haupt = haupt;
        _dienste = haupt.Dienste;
        _nachpruefung = new Nachpruefung(_dienste.Einstellungen);
        _gespeichert = anlage;
        _modellId = anlage.Eckdaten.ModellId;
        _batterieId = anlage.Eckdaten.BatterieId;
        Eckdaten = anlage.Eckdaten;

        Name = anlage.Name;
        Ort = anlage.Ort;
        Geraetetyp = anlage.Geraetetyp;
        Batterietyp = anlage.Batterietyp;
        Seriennummer = anlage.Seriennummer;
        Firmware = anlage.Firmware;
        Module = anlage.Eckdaten.Module;
        WpText = anlage.Eckdaten.Wp == 0 ? "" : anlage.Eckdaten.Wp.ToString(CultureInfo.InvariantCulture);
        CosPhi = anlage.Eckdaten.CosPhi?.ToString("0.00", CultureInfo.InvariantCulture);
        WeitererWechselrichter = anlage.Eckdaten.WeitererWechselrichter;
        Generator = anlage.Eckdaten.Generator;

        Modelle =
        [
            .. Modul.Modelle.Select(m => new Wahl(m.Id, Anzeige.Leistung(m), Anzeige.Art(m.Art), WaehleModell)),
            new Wahl(AnderesModell, "Anderes", "Modell", WaehleModell),
        ];
        FotosWechselrichter = Fotos(Typenschild.Wechselrichter);
        FotosBatterie = Fotos(Typenschild.Batterie);
        _staende = _dienste.Anlagen.Schritte(Id);
        _satz = Auswahl.Berechne(Modul, Eckdaten);
        Schritte = Auswahl.Schritte(Modul, Eckdaten);
        MarkiereWahl();
        Berechne();
        LiesGemerkte();
        _bereit = true;
    }

    public Guid Id => _gespeichert.Id;

    public Anlagenart Art => _gespeichert.Art;

    /// <summary>Die Anlage, wie sie in der Datenbank steht.</summary>
    internal Anlage Gespeichert => _gespeichert;

    private IHerstellerModul Modul => _dienste.Modul;

    // Eingaben

    [ObservableProperty]
    public partial string Name { get; set; }

    [ObservableProperty]
    public partial string? NameFehler { get; private set; }

    [ObservableProperty]
    public partial string Ort { get; set; }

    /// <summary>Genaue Bezeichnung auf dem Typenschild, frei getippt.</summary>
    [ObservableProperty]
    public partial string Geraetetyp { get; set; }

    /// <summary>Genaue Bezeichnung auf dem Typenschild der Batterie, frei getippt.</summary>
    [ObservableProperty]
    public partial string Batterietyp { get; set; }

    public Fotoliste FotosWechselrichter { get; }

    public Fotoliste FotosBatterie { get; }

    [ObservableProperty]
    public partial string Seriennummer { get; set; }

    [ObservableProperty]
    public partial string Firmware { get; set; }

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(WenigerModuleCommand), nameof(MehrModuleCommand))]
    [NotifyPropertyChangedFor(nameof(ModuleText))]
    public partial int Module { get; set; }

    public string ModuleText => Module == 0 ? "–" : Module.ToString(CultureInfo.InvariantCulture);

    [ObservableProperty]
    public partial string WpText { get; set; }

    [ObservableProperty]
    public partial string? WpFehler { get; private set; }

    /// <summary>Null, bis der Installateur die Vorgabe des Netzbetreibers wählt.</summary>
    [ObservableProperty]
    public partial string? CosPhi { get; set; }

    [ObservableProperty]
    public partial bool WeitererWechselrichter { get; set; }

    [ObservableProperty]
    public partial bool Generator { get; set; }

    public IReadOnlyList<Wahl> Modelle { get; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HatBatteriewahl))]
    public partial IReadOnlyList<Wahl> Batterien { get; private set; } = [];

    public bool HatBatteriewahl => Batterien.Count > 1;

    public IReadOnlyList<string> CosPhiWerte { get; } = ["0.90", "0.92", "0.95"];

    // Ergebnis

    /// <summary>Die gültigen Eckdaten, mit denen gerechnet wird.</summary>
    [ObservableProperty]
    public partial Eckdaten Eckdaten { get; private set; }

    public ObservableCollection<SollwertZeile> Sollwerte { get; } = [];

    /// <summary>Alle Werte, die sich die App für offene Sollwerte gemerkt hat, auch von anderen Kombinationen.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(GemerkteText))]
    public partial IReadOnlyList<GemerkterWert> GemerkteWerte { get; private set; } = [];

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(GemerkteText))]
    public partial bool ZeigtGemerkte { get; private set; }

    public string GemerkteText => ZeigtGemerkte ? "Gemerkte Werte ausblenden" : $"Gemerkte Werte ansehen ({GemerkteWerte.Count})";

    [RelayCommand]
    private void ZeigeGemerkte() => ZeigtGemerkte = !ZeigtGemerkte;

    [ObservableProperty]
    public partial IReadOnlyList<Hinweis> Hinweise { get; private set; } = [];

    [ObservableProperty]
    public partial IReadOnlyList<Schritt> Schritte { get; private set; }

    /// <summary>Gibt es für das gewählte Modell Regeln?</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ModellUnbekannt), nameof(ZeigtSollwerte))]
    public partial bool ModellBekannt { get; private set; }

    /// <summary>«Anderes Modell» ist gewählt, oder eine Id, die diese Regeln nicht kennen.</summary>
    public bool ModellUnbekannt => !ModellBekannt && Eckdaten.ModellId.Length > 0;

    /// <summary>Sagt, was noch zu wählen ist. Null, sobald gerechnet werden kann.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ZeigtSollwerte))]
    public partial string? Auswahlhinweis { get; private set; }

    public bool ZeigtSollwerte => ModellBekannt && Auswahlhinweis is null;

    [ObservableProperty]
    public partial string Beschreibung { get; private set; } = "";

    /// <summary>Nennt die bestätigten Schritte, die nach einer Änderung nochmals dran sind.</summary>
    [ObservableProperty]
    public partial string? Aenderungswarnung { get; private set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Ungespeichert))]
    public partial string? Speicherfehler { get; private set; }

    /// <summary>Bekanntes Modell, Solarleistung eingetragen, keine ungültige Eingabe.</summary>
    [ObservableProperty]
    public partial bool EinrichtungMoeglich { get; private set; }

    [ObservableProperty]
    public partial string Notiz { get; private set; } = "";

    // Schema

    public string SchemaLeistung => Modell is { } m ? Anzeige.Leistung(m) : "";

    public string SchemaArt => Modell is { } m ? $"Deye {Anzeige.Art(m.Art)}" : "";

    public string SchemaSolar => Eckdaten.Wp == 0 ? "Solarmodule" : Anzeige.Kilowattpeak(Eckdaten.Wp);

    public string SchemaBatterie => Anzeige.Module(Modul, Eckdaten);

    /// <summary>Eine Fläche je Batteriemodul.</summary>
    public IReadOnlyList<int> Batteriezellen => [.. Enumerable.Range(1, Eckdaten.Module)];

    public string SchemaName =>
        $"Schema der Anlage: {SchemaSolar}, Batterie {SchemaBatterie}, Wechselrichter {SchemaLeistung}, Verbraucher und Netz";

    private Modell? Modell => Modul.Modelle.FirstOrDefault(m => m.Id == Eckdaten.ModellId);

    // Weiter

    private string Ziel => Art == Anlagenart.Bestand ? ReiterId.Pruefung
        : Fortschritt.Fertig ? ReiterId.Protokoll
        : ReiterId.Einrichtung;

    public string WeiterText => Ziel switch
    {
        ReiterId.Pruefung => "Zur Prüfung",
        ReiterId.Protokoll => "Zum Protokoll",
        _ => Fortschritt.Begonnen ? "Einrichtung fortsetzen" : "Einrichtung starten",
    };

    /// <summary>Solange die Ansicht dahinter fehlt, gibt es auch keinen Knopf.</summary>
    public bool ZeigtWeiter => ModellBekannt && _haupt.IstAngemeldet(Ziel);

    public Fortschritt Fortschritt => new(Schritte, _staende, _betroffen);

    public string? Ungespeichert =>
        Speicherfehler is not null ? "Die letzte Änderung liess sich nicht speichern."
        : NameFehler is not null ? "Der Name fehlt. Gespeichert bleibt der bisherige."
        : WpFehler is not null ? "Die Leistung der Solarmodule ist keine gültige Zahl und nicht gespeichert."
        : Sollwerte.FirstOrDefault(z => z.HatFehler || z.IstGetippt) is { } z ? $"Der Wert bei «{z.Feld}» ist nicht gespeichert."
        : FotosWechselrichter.Laufend + FotosBatterie.Laufend > 0 ? "Ein Foto wird noch übernommen."
        : _getippt ? "Die letzte Eingabe ist noch nicht gespeichert."
        : null;

    public void UebernimmEingaben()
    {
        foreach (var zeile in Sollwerte.ToList())
        {
            zeile.Uebernimm();
        }

        if (_getippt)
        {
            Uebernimm();
        }
    }

    public void Dispose()
    {
        _geschlossen = true;
        FotosWechselrichter.Dispose();
        FotosBatterie.Dispose();
    }

    private Fotoliste Fotos(string id) => new(_haupt, Id, id, fehler =>
    {
        // Steht die Seite nicht mehr da, sähe den Fehler niemand.
        if (_geschlossen || _haupt.Inhalt != this)
        {
            _haupt.Meldung = $"{Typenschild.Name(id)}: {fehler}";
        }
    }, $"{Typenschild.Name(id)}, Foto hinzufügen");

    /// <summary>Liest den Stand der Schritte und die abgetippten Werte neu, etwa nach der Einrichtung.</summary>
    public void Aktualisiere()
    {
        _staende = _dienste.Anlagen.Schritte(Id);
        if (Sollwerte.All(z => !z.HatFehler && !z.IstGetippt))
        {
            Sollwerte.Clear();
        }

        Berechne();
        LiesGemerkte();
    }

    [RelayCommand(CanExecute = nameof(KannWeniger))]
    private void WenigerModule() => Module--;

    private bool KannWeniger => Module > 1;

    [RelayCommand(CanExecute = nameof(KannMehr))]
    private void MehrModule() => Module++;

    private bool KannMehr => Module < MaxModule;

    // Auch solange die Leistung erst getippt ist: Der Klick übernimmt sie.
    private bool KannWeiter => Schritte.Count > 0 && LiesWp() > 0;

    [RelayCommand(CanExecute = nameof(KannWeiter))]
    private void Weiter() => _haupt.OeffneReiter(Ziel);

    [RelayCommand]
    private void Loesche() => _haupt.FrageLoeschen(this);

    [RelayCommand]
    private void NochmalsSpeichern() => Uebernimm();

    partial void OnNameChanged(string value) => PruefeText();

    partial void OnOrtChanged(string value) => PruefeText();

    partial void OnGeraetetypChanged(string value) => PruefeText();

    partial void OnBatterietypChanged(string value) => PruefeText();

    partial void OnSeriennummerChanged(string value) => PruefeText();

    partial void OnFirmwareChanged(string value) => PruefeText();

    partial void OnModuleChanged(int value) => Uebernimm();

    partial void OnWpTextChanged(string value) => PruefeText();

    partial void OnCosPhiChanged(string? value) => Uebernimm();

    partial void OnWeitererWechselrichterChanged(bool value) => Uebernimm();

    partial void OnGeneratorChanged(bool value) => Uebernimm();

    private void WaehleModell(string id)
    {
        if (!_bereit || id == _modellId)
        {
            return;
        }

        _modellId = id;
        if (Modul.Modelle.FirstOrDefault(m => m.Id == id) is { } modell
            && Modul.Batterien.FirstOrDefault(b => b.Id == _batterieId)?.Art != modell.Art)
        {
            // Gibt es nur eine passende Batterie, ist nichts zu wählen. Sonst bleibt die Wahl offen.
            var passend = Modul.Batterien.Where(b => b.Art == modell.Art).ToList();
            _batterieId = _letzteBatterie.GetValueOrDefault(modell.Art)
                ?? (passend.Count == 1 ? passend[0].Id : "");
        }

        MarkiereWahl();
        Uebernimm();
    }

    private void WaehleBatterie(string id)
    {
        if (!_bereit || id == _batterieId)
        {
            return;
        }

        _batterieId = id;
        MarkiereWahl();
        Uebernimm();
    }

    private void MarkiereWahl()
    {
        var modell = Modul.Modelle.FirstOrDefault(m => m.Id == _modellId);
        foreach (var wahl in Modelle)
        {
            wahl.Gewaehlt = _modellId.Length > 0 && wahl.Id == (modell?.Id ?? AnderesModell);
        }

        var passend = Modul.Batterien.Where(b => b.Art == modell?.Art).ToList();
        if (!passend.Select(b => b.Id).SequenceEqual(Batterien.Select(b => b.Id)))
        {
            Batterien = [.. passend.Select(b => new Wahl(b.Id, Anzeige.Batterie(b), "", WaehleBatterie))];
        }

        foreach (var wahl in Batterien)
        {
            wahl.Gewaehlt = wahl.Id == _batterieId;
        }

        if (Modul.Batterien.FirstOrDefault(b => b.Id == _batterieId) is { } batterie)
        {
            _letzteBatterie[batterie.Art] = batterie.Id;
        }
    }

    // Beim Tippen nur prüfen. Aus «9600» würde sonst unterwegs eine Anlage mit 9 Wp.
    private void PruefeText()
    {
        if (!_bereit)
        {
            return;
        }

        _getippt = true;
        PruefeName();
        LiesWp();
        AktualisiereFreigabe();
    }

    private void PruefeName() =>
        NameFehler = string.IsNullOrWhiteSpace(Name) ? "Die Anlage braucht einen Namen." : null;

    // Prüft alle Eingaben, speichert die gültigen und rechnet neu.
    private void Uebernimm()
    {
        if (!_bereit)
        {
            return;
        }

        PruefeName();
        var wp = LiesWp();
        var neu = _gespeichert with
        {
            Name = NameFehler is null ? Name.Trim() : _gespeichert.Name,
            Ort = Ort.Trim(),
            Geraetetyp = Geraetetyp.Trim(),
            Batterietyp = Batterietyp.Trim(),
            Seriennummer = Seriennummer.Trim(),
            Firmware = Firmware.Trim(),
            Eckdaten = new Eckdaten(_modellId, _batterieId, Module, wp ?? Eckdaten.Wp,
                CosPhi is null ? null : decimal.Parse(CosPhi, CultureInfo.InvariantCulture),
                WeitererWechselrichter, Generator),
        };

        Speicherfehler = Versuche(() =>
        {
            if (neu == _gespeichert)
            {
                return;
            }

            if (neu.Eckdaten != _gespeichert.Eckdaten)
            {
                var alt = _gespeichert.Eckdaten;
                _dienste.Eckdatenwechsel.Merke(Id, alt);
                _nachpruefung.Merke(Id, Auswahl.Schritte(Modul, alt), Auswahl.Berechne(Modul, alt), _staende);
            }

            neu = neu with { Geaendert = _dienste.Jetzt };
            _dienste.Anlagen.Speichere(neu);
            _gespeichert = neu;
        });

        Eckdaten = neu.Eckdaten;
        _getippt = Speicherfehler is not null;
        Speicherfehler ??= Versuche(Berechne);
        _haupt.AnlageGeaendert(this);
    }

    private static string Aufzaehlung(IReadOnlyList<string> teile) => teile.Count < 2
        ? string.Concat(teile)
        : $"{string.Join(", ", teile.Take(teile.Count - 1))} und {teile[^1]}";

    private int? LiesWp()
    {
        if (string.IsNullOrWhiteSpace(WpText))
        {
            WpFehler = null;
            return 0;
        }

        var (text, fehler) = Werteingabe.Lies(WpText, "solar.max", "Wp", Eingabeart.Zahl);
        Zahleneingabe.Lies(text ?? "", out var wert);
        WpFehler = fehler is not null ? fehler
            : wert != decimal.Truncate(wert) ? "Bitte eine ganze Zahl in Wp, zum Beispiel 9600."
            : wert <= 0 ? "Die Leistung muss grösser als 0 sein."
            : wert > MaxWp ? "Diese Leistung ist zu gross."
            : null;
        return WpFehler is null ? (int)wert : null;
    }

    private void Berechne()
    {
        _satz = Auswahl.Berechne(Modul, Eckdaten);
        Schritte = Auswahl.Schritte(Modul, Eckdaten);
        ModellBekannt = Modell is not null;
        var fehlt = Auswahl.Fehlt(Modul, Eckdaten);
        Auswahlhinweis = fehlt.Count == 0 ? null : $"Wähle links noch: {Aufzaehlung(fehlt)}.";

        // Das unbekannte Modell hat schon eine eigene grosse Warnung.
        Hinweise = [.. _satz.Hinweise.Where(h => h.Code != "MODELL_UNBEKANNT")];
        Sollwerte.Uebernimm(BaueZeilen());
        Beschreibung = string.Join(", ", new[]
            {
                _gespeichert.Ort, Anzeige.Geraet(Modul, Eckdaten), Anzeige.Module(Modul, Eckdaten),
            }.Where(t => t.Length > 0));

        _betroffen = _nachpruefung.Betroffen(Id, Schritte, _satz, _staende);
        Aenderungswarnung = _betroffen.Count == 0 ? null
            : "Seit der Bestätigung haben sich Sollwerte geändert. Prüfe diese Schritte am Gerät nochmals: "
                + string.Join(", ", _betroffen.Select(s => $"{s.Nr} {s.Titel}")) + ".";

        AktualisiereFreigabe();
        foreach (var name in new[]
                 {
                     nameof(SchemaLeistung), nameof(SchemaArt), nameof(SchemaSolar), nameof(SchemaBatterie),
                     nameof(SchemaName), nameof(Batteriezellen), nameof(WeiterText), nameof(ZeigtWeiter), nameof(Fortschritt),
                     nameof(ModellUnbekannt),
                 })
        {
            OnPropertyChanged(name);
        }
    }

    private void AktualisiereFreigabe()
    {
        EinrichtungMoeglich = Schritte.Count > 0 && Eckdaten.Wp > 0 && WpFehler is null;
        Notiz = WpFehler is not null || Eckdaten.Wp == 0
                ? "Trage zuerst die Leistung der Solarmodule ein. Danach geht es weiter."
            : Sollwerte.Any(z => z.IstOffen)
                ? "Werte mit «offen» tippst du selbst ein. Die App rechnet sie erst, wenn die Regel bestätigt ist."
            : "Jeder Sollwert nennt die Regel und ihre Quelle.";
        OnPropertyChanged(nameof(Ungespeichert));
        WeiterCommand.NotifyCanExecuteChanged();
    }

    private void LiesGemerkte() => GemerkteWerte = Vorgabewerte.Liste(Modul, _dienste.Vorgaben.Alle(), FrageVergessen);

    private void FrageVergessen(Vorgabe v) => _haupt.Frage("Gemerkten Wert löschen?",
        "Die App schlägt ihn dann nicht mehr vor. Bei den Anlagen ändert sich nichts.", "Wert löschen", () =>
        {
            _haupt.Meldung = Versuche(() =>
            {
                _dienste.Vorgaben.Loesche(v.ModellId, v.BatterieId, v.Module, v.SollwertId);
                LiesGemerkte();
            }, "Nicht gelöscht");
        });

    // Unveränderte Zeilen bleiben dieselben Objekte, damit eine halbe Eingabe darin nicht verloren geht.
    private List<SollwertZeile> BaueZeilen()
    {
        var inhalte = Sollwerttabelle.Baue(Modul, Eckdaten, _satz, Schritte);
        var hoechstensA = Modell?.GeraeteMaxA ?? 0;
        var istwerte = inhalte.Any(i => i.Offen is not null)
            ? _dienste.Anlagen.Istwerte(Id).ToDictionary(i => i.SollwertId)
            : [];
        var alte = istwerte.Count > 0 ? _dienste.Eckdatenwechsel.Nochmals(Id, Eckdaten) : new HashSet<string>();
        return [.. inhalte.Select(i =>
            Sollwerte.FirstOrDefault(z => z.Inhalt == i && z.HoechstensA == hoechstensA
                && (i.Offen is null || (z.IstAlt, z.IstGelesen) == Lage(i.Offen.Id)))
            ?? new SollwertZeile(i, i.Offen is { } o ? istwerte.GetValueOrDefault(o.Id) : null, hoechstensA,
                i.Offen is { } a && alte.Contains(a.Id), SpeichereIstwert,
                (id, wert) => _dienste.Modul.PruefeEingabe(Eckdaten, id, wert)?.Text))];

        (bool Alt, bool Gelesen) Lage(string id) => (alte.Contains(id),
            istwerte.GetValueOrDefault(id)?.Herkunft == Herkunft.Ausgelesen);
    }

    // Null löscht den Wert.
    private string? SpeichereIstwert(string sollwertId, string? wert) => Versuche(() =>
    {
        if (wert is null)
        {
            OeffneSchritte([sollwertId]);
        }

        _dienste.Entscheide.SetzeZurueck(Id, sollwertId);
        if (wert is null)
        {
            _dienste.Anlagen.LoescheIstwert(Id, sollwertId);
            _dienste.Vorgesehen.Vergiss(Id, sollwertId);
        }
        else
        {
            // Hier steht, was eingestellt werden soll. Abgelesen ist es damit noch nicht.
            var ist = new Istwert(Id, sollwertId, wert, _dienste.Jetzt, Herkunft.Abgetippt);
            _dienste.Anlagen.SpeichereIstwert(ist);
            _dienste.Vorgesehen.Merke(Id, sollwertId, ist.Zeit);
        }

        _dienste.Eckdatenwechsel.Bestaetigt(Id, sollwertId);
    });

    /// <summary>
    /// Öffnet die bestätigten Schritte mit diesen Sollwerten wieder. Ein Schritt, dem ein Wert fehlt oder dessen
    /// Wert nicht mehr stimmt, ist nicht mehr eingestellt. Vor der Änderung am Wert aufrufen: Scheitert es, bleibt alles.
    /// </summary>
    internal IReadOnlyList<Schritt> OeffneSchritte(IReadOnlyCollection<string> sollwertIds)
    {
        _staende = _dienste.Anlagen.Schritte(Id);
        var schritte = Schritte.Where(s => _staende.GetValueOrDefault(s.Id) == Schrittstand.Erledigt
            && s.Felder.Any(f => sollwertIds.Contains(f.SollwertId))).ToList();
        foreach (var schritt in schritte)
        {
            _dienste.Anlagen.SetzeSchritt(Id, schritt.Id, Schrittstand.Offen);
        }

        _staende = _dienste.Anlagen.Schritte(Id);
        _betroffen = _nachpruefung.Betroffen(Id, Schritte, _satz, _staende);
        OnPropertyChanged(nameof(Fortschritt));
        OnPropertyChanged(nameof(WeiterText));
        OnPropertyChanged(nameof(ZeigtWeiter));
        return schritte;
    }

    private static string? Versuche(Action speichern, string was = "Nicht gespeichert")
    {
        try
        {
            speichern();
            return null;
        }
        catch (Exception e) when (HauptModell.IstSpeicherfehler(e))
        {
            return $"{was}: {e.Message}";
        }
    }
}
