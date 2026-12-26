using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using WrAssistent.Kern;
using static WrAssistent.Daten.Tests.Testbilder;

namespace WrAssistent.Daten.Tests;

public sealed class WiederherstellungTests : IDisposable
{
    private const string Passwort = "nur-zum-Testen-ü";
    private static readonly DateTimeOffset Jetzt = new(2026, 6, 15, 10, 0, 0, TimeSpan.Zero);

    private readonly Testordner _ordner = new();
    private readonly Uhr _uhr = new();
    private readonly Wiederherstellung _wiederherstellung;
    private readonly string _daten; // der Datenordner «dieses Rechners»
    private readonly string _ziel;

    public WiederherstellungTests()
    {
        _wiederherstellung = new Wiederherstellung(_uhr);
        _daten = _ordner.Datei("daten");
        _ziel = Directory.CreateDirectory(_ordner.Datei("ziel")).FullName;
    }

    public void Dispose() => _ordner.Dispose();

    private sealed class Uhr : TimeProvider
    {
        public DateTimeOffset Zeit { get; set; } = Jetzt;
        public override DateTimeOffset GetUtcNow() => Zeit;
        public override TimeZoneInfo LocalTimeZone { get; } =
            TimeZoneInfo.CreateCustomTimeZone("Test", TimeSpan.FromHours(2), "Test", "Test");
    }

    private static string Db(string ordner) => Path.Combine(ordner, "daten.db");

    // Eine Anlage mit allem, was dazugehört.
    private Guid Fuelle(Datenbank db, string name, int fotos = 1)
    {
        var id = Guid.NewGuid();
        var speicher = new AnlagenSpeicher(db);
        speicher.Speichere(new Anlage(id, name, "Zürich", Anlagenart.Bestand,
            new Eckdaten("m", "b", 2, 9000, 0.92m, true, false), "Typ", "SN-0", "1.0", Jetzt, "Batterie " + name));
        new VorgabenSpeicher(db).Speichere(new("m", "b", 2, "ladestrom", "123", Jetzt));
        speicher.SetzeBemerkung(id, "Bemerkung zu " + name);
        speicher.SetzeSchritt(id, "batterie", Schrittstand.Erledigt);
        speicher.SpeichereIstwert(new(id, "spannung", "43.6", Jetzt, Herkunft.Abgetippt));
        speicher.SpeichereEntscheidung(new(id, "spannung", Entscheid.Abgelehnt, "Grund für " + name));
        speicher.SpeichereVerbindung(new(id, "192.0.2.1", 4_100_000_001, 1, Verbindungsart.Solarman, "FW", "m"));
        var quelle = _ordner.Datei("quelle.jpg");
        File.WriteAllBytes(quelle, Jpeg());
        for (var i = 0; i < fotos; i++)
            new FotoSpeicher(db).Importiere(id, "typenschild", quelle);
        return id;
    }

    private string Sichere(Datenbank db)
    {
        var ergebnis = new Sicherung(db, Path.Combine(Path.GetDirectoryName(db.Pfad)!, "fotos"), _uhr)
            .Erstelle(_ziel, Passwort);
        Assert.True(ergebnis.Erfolg, ergebnis.Fehler);
        Assert.Null(ergebnis.Warnungen);
        return ergebnis.Pfad!;
    }

    // Eine Sicherung von einem anderen Rechner.
    private string FremdeSicherung(string name = "gesichert", IReadOnlyList<string>? migrationen = null)
    {
        using var db = Datenbank.Oeffne(Db(_ordner.Datei("quelle-" + Guid.NewGuid().ToString("N"))),
            migrationen ?? Datenbank.Migrationen);
        if (migrationen is null)
            Fuelle(db, name);
        return Sichere(db);
    }

    private void AktuellerStand(string name = "aktuell")
    {
        using (var db = Datenbank.Oeffne(Db(_daten)))
        {
            Fuelle(db, name, fotos: 2);
            new Einstellungen(db).Setze("sonst", "aktuell");
        }
        File.WriteAllText(Path.Combine(_daten, "sicherung.tresor"), "tresor");
        File.WriteAllText(Path.Combine(_daten, "notiz.txt"), "fremde Datei");
    }

    // Alle Dateien mit Prüfsumme, ohne die abgelegten Stände.
    private static SortedDictionary<string, string> Abbild(string ordner, bool mitVorher = true)
    {
        var bild = new SortedDictionary<string, string>(StringComparer.Ordinal);
        if (!Directory.Exists(ordner))
            return bild;
        foreach (var pfad in Directory.GetFiles(ordner, "*", SearchOption.AllDirectories))
        {
            var name = Path.GetRelativePath(ordner, pfad).Replace('\\', '/');
            if (mitVorher || !name.StartsWith("vor-wiederherstellung/", StringComparison.Ordinal))
                bild[name] = Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(pfad)));
        }
        return bild;
    }

    private static string Anlagenname(string ordner) =>
        (string)Testordner.Sql(Db(ordner), "SELECT group_concat(name, ',') FROM anlagen")!;

    private string[] Staende() => Directory.Exists(Path.Combine(_daten, "vor-wiederherstellung"))
        ? Directory.GetDirectories(Path.Combine(_daten, "vor-wiederherstellung")).Order(StringComparer.Ordinal).ToArray()
        : [];

    private static void KeineReste(string ordner)
    {
        Assert.Empty(Directory.GetFileSystemEntries(ordner, "wiederherstellung*"));
        Assert.False(File.Exists(Db(ordner) + "-wal"));
    }

    // Verpackt beliebigen Inhalt als richtig verschlüsselte Sicherung.
    private string Gebastelt(Action<ZipArchive> fuelle)
    {
        var puffer = new MemoryStream();
        using (var zip = new ZipArchive(puffer, ZipArchiveMode.Create, leaveOpen: true))
            fuelle(zip);
        var pfad = Path.Combine(_ziel, $"gebastelt-{Guid.NewGuid():N}.wrsicherung");
        using var strom = File.Create(pfad);
        SicherungsFormat.Verschluessle(strom, puffer.ToArray(), Passwort);
        return pfad;
    }

    private static void Lege(ZipArchive zip, string name, byte[] daten)
    {
        using var strom = zip.CreateEntry(name).Open();
        strom.Write(daten);
    }

    private static Dictionary<string, byte[]> Inhalt(string sicherung)
    {
        using var strom = File.OpenRead(sicherung);
        using var zip = new ZipArchive(new MemoryStream(SicherungsFormat.Entschluessle(strom, Passwort)));
        return zip.Entries.ToDictionary(e => e.FullName, e =>
        {
            using var quelle = e.Open();
            var kopie = new MemoryStream();
            quelle.CopyTo(kopie);
            return kopie.ToArray();
        });
    }

    private static object Verzeichnis(string name, byte[] daten) => new
    {
        name, groesse = daten.LongLength, sha256 = Convert.ToHexStringLower(SHA256.HashData(daten)),
    };

    // Eine echte Sicherung mit verändertem Verzeichnis oder veränderten Einträgen.
    private string Veraendert(Action<JsonNode, Dictionary<string, byte[]>> aendere)
    {
        var inhalt = Inhalt(FremdeSicherung());
        var json = JsonNode.Parse(inhalt["inhalt.json"])!;
        inhalt.Remove("inhalt.json");
        aendere(json, inhalt);
        return Gebastelt(zip =>
        {
            foreach (var (name, daten) in inhalt)
                Lege(zip, name, daten);
            Lege(zip, "inhalt.json", Encoding.UTF8.GetBytes(json.ToJsonString()));
        });
    }

    private void WirdAbgelehnt<T>(string sicherung, string passwort = Passwort) where T : Exception
    {
        AktuellerStand();
        var vorher = Abbild(_daten);
        var schritte = new List<string>();
        _wiederherstellung.Haltepunkt = schritte.Add;

        Assert.Throws<T>(() => _wiederherstellung.Pruefe(sicherung, passwort));
        var fehler = Assert.Throws<T>(() => _wiederherstellung.StelleWiederHer(sicherung, passwort, _daten));

        Assert.DoesNotContain(passwort, fehler.Message);
        Assert.Equal(vorher, Abbild(_daten));
        Assert.Empty(schritte);
    }

    [Fact]
    public void Rundreise_in_leeren_Ordner()
    {
        var quelle = _ordner.Datei("erster-rechner");
        string sicherung;
        using (var db = Datenbank.Oeffne(Db(quelle)))
        {
            Fuelle(db, "Haus Müller");
            Fuelle(db, "Haus Süd", fotos: 2);
            sicherung = Sichere(db);
        }

        _wiederherstellung.StelleWiederHer(sicherung, Passwort, _daten);

        using var alt = Datenbank.Oeffne(Db(quelle));
        using var neu = Datenbank.Oeffne(Db(_daten));
        var (a, b) = (new AnlagenSpeicher(alt), new AnlagenSpeicher(neu));
        Assert.Equal(2, b.Alle().Count);
        Assert.Equal(a.Alle(), b.Alle());
        Assert.Equal("123", Assert.Single(new VorgabenSpeicher(neu).Alle()).Wert);
        foreach (var anlage in a.Alle())
        {
            Assert.Equal(a.Bemerkung(anlage.Id), b.Bemerkung(anlage.Id));
            Assert.Equal(a.Schritte(anlage.Id), b.Schritte(anlage.Id));
            Assert.Equal(a.Istwerte(anlage.Id), b.Istwerte(anlage.Id));
            Assert.Equal(a.Entscheidungen(anlage.Id), b.Entscheidungen(anlage.Id));
            Assert.Equal(a.Verbindung(anlage.Id), b.Verbindung(anlage.Id));
            var fotos = new FotoSpeicher(neu).Fotos(anlage.Id);
            Assert.NotEmpty(fotos);
            Assert.Equal(new FotoSpeicher(alt).Fotos(anlage.Id), fotos);
            foreach (var foto in fotos)
                Assert.Equal(foto.Sha256,
                    Convert.ToHexStringLower(SHA256.HashData(File.ReadAllBytes(new FotoSpeicher(neu).Pfad(foto)))));
        }
        Assert.Empty(Staende());
        Assert.Empty(Directory.GetFileSystemEntries(_daten, "wiederherstellung*"));
    }

    [Fact]
    public void Pruefe_nennt_den_Inhalt_und_schreibt_nichts()
    {
        var sicherung = FremdeSicherung();
        var vorher = Abbild(Path.GetDirectoryName(_ziel)!);

        var inhalt = _wiederherstellung.Pruefe(sicherung, Passwort);

        Assert.Equal(new SicherungsInhalt(Jetzt, 1, Datenbank.Migrationen.Count), inhalt);
        Assert.Equal(vorher, Abbild(Path.GetDirectoryName(_ziel)!));
    }

    [Fact]
    public void Falsches_Passwort() =>
        WirdAbgelehnt<PasswortFalschOderBeschaedigt>(FremdeSicherung(), "ein-anderes-Passwort");

    [Theory]
    [InlineData(0)]
    [InlineData(5)]
    [InlineData(25)]
    [InlineData(100)]
    [InlineData(-1)]
    public void Ein_Byte_veraendert(int stelle)
    {
        var sicherung = FremdeSicherung();
        var daten = File.ReadAllBytes(sicherung);
        daten[stelle < 0 ? daten.Length + stelle : stelle] ^= 1;
        File.WriteAllBytes(sicherung, daten);

        WirdAbgelehnt<PasswortFalschOderBeschaedigt>(sicherung);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(20)]
    [InlineData(48)]
    [InlineData(-1)]
    public void Abgeschnittene_Datei(int laenge)
    {
        var sicherung = FremdeSicherung();
        using (var strom = new FileStream(sicherung, FileMode.Open))
            strom.SetLength(laenge < 0 ? strom.Length + laenge : laenge);

        WirdAbgelehnt<PasswortFalschOderBeschaedigt>(sicherung);
    }

    [Fact]
    public void Fehlende_Datei_ergibt_eine_klare_Meldung() =>
        WirdAbgelehnt<WiederherstellungFehler>(Path.Combine(_ziel, "gibt-es-nicht.wrsicherung"));

    [Theory]
    [InlineData("../x")]
    [InlineData("fotos/../../x")]
    [InlineData("fotos/..\\x")]
    [InlineData("/x")]
    [InlineData("C:\\x")]
    [InlineData("fotos/CON.jpg")]
    [InlineData("fotos/0123456789abcdef0123456789abcdef.jpg:x")]
    [InlineData("fotos/0123456789ABCDEF0123456789ABCDEF.jpg")]
    [InlineData("sicherung.tresor")]
    [InlineData("daten.db-wal")]
    [InlineData("fotos/")]
    public void Pfade_im_ZIP(string name)
    {
        // Auch wenn der Eintrag im Verzeichnis steht und seine Prüfsumme stimmt.
        var sicherung = Veraendert((json, dateien) =>
        {
            dateien[name] = [1, 2, 3];
            json["dateien"]!.AsArray().Add(JsonSerializer.SerializeToNode(Verzeichnis(name, [1, 2, 3])));
        });

        WirdAbgelehnt<PasswortFalschOderBeschaedigt>(sicherung);
        Assert.False(File.Exists(_ordner.Datei("x")));
    }

    [Fact]
    public void Eintrag_ohne_Verzeichnis_wird_abgelehnt() =>
        WirdAbgelehnt<PasswortFalschOderBeschaedigt>(Veraendert((_, dateien) =>
            dateien["fotos/0123456789abcdef0123456789abcdef.jpg"] = [1]));

    [Fact]
    public void Doppelter_Eintrag_wird_abgelehnt()
    {
        var inhalt = Inhalt(FremdeSicherung());

        WirdAbgelehnt<PasswortFalschOderBeschaedigt>(Gebastelt(zip =>
        {
            foreach (var (name, daten) in inhalt)
                Lege(zip, name, daten);
            Lege(zip, "daten.db", inhalt["daten.db"]);
        }));
    }

    [Fact]
    public void Falsche_Pruefsumme_wird_abgelehnt() =>
        WirdAbgelehnt<PasswortFalschOderBeschaedigt>(Veraendert((_, dateien) =>
            dateien[dateien.Keys.First(k => k.StartsWith("fotos/", StringComparison.Ordinal))][^1] ^= 1));

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Beschaedigte_Datenbank_in_der_Sicherung(bool ganz)
    {
        // Das Verzeichnis stimmt, nur SQLite merkt den Schaden.
        WirdAbgelehnt<PasswortFalschOderBeschaedigt>(Veraendert((json, dateien) =>
        {
            var db = dateien["daten.db"];
            Array.Clear(db, ganz ? 0 : 4096, ganz ? 4096 : db.Length - 4096);
            var liste = json["dateien"]!.AsArray();
            liste.RemoveAt(0);
            liste.Add(JsonSerializer.SerializeToNode(Verzeichnis("daten.db", db)));
        }));
    }

    [Fact]
    public void Falsche_Anzahl_Anlagen_wird_abgelehnt() =>
        WirdAbgelehnt<PasswortFalschOderBeschaedigt>(Veraendert((json, _) => json["anlagen"] = 7));

    [Fact]
    public void Aufgeblaehtes_ZIP_wird_abgelehnt()
    {
        // 64 MB und ein Byte Nullen, gepackt nur wenige Kilobyte.
        var gross = Gebastelt(zip => Lege(zip, "inhalt.json", new byte[64 * 1024 * 1024 + 1]));
        Assert.True(new FileInfo(gross).Length < 1_000_000);

        WirdAbgelehnt<PasswortFalschOderBeschaedigt>(gross);
    }

    [Fact]
    public void Zu_grosse_Summe_wird_abgelehnt()
    {
        // Behauptet im Verzeichnis des ZIP je 1.5 GB für zwei Einträge, ohne sie zu enthalten.
        var klar = new MemoryStream();
        var inhalt = Inhalt(FremdeSicherung());
        using (var zip = new ZipArchive(klar, ZipArchiveMode.Create, leaveOpen: true))
            foreach (var (name, daten) in inhalt)
                Lege(zip, name, daten);
        var bytes = klar.ToArray();
        for (var i = 0; i < bytes.Length - 4; i++)
        {
            if (bytes.AsSpan(i, 4).SequenceEqual("PK\u0001\u0002"u8)
                && !bytes.AsSpan(i + 46).StartsWith("inhalt.json"u8))
                BitConverter.TryWriteBytes(bytes.AsSpan(i + 24), 1_500_000_000u);
        }

        using var gelesen = new ZipArchive(new MemoryStream(bytes));
        var fehler = Assert.Throws<InvalidDataException>(() => SicherungsFormat.PruefeInhalt(gelesen));
        Assert.Contains("zu gross", fehler.Message);
    }

    [Fact]
    public void Neueres_Schema_ist_zu_neu() =>
        WirdAbgelehnt<SicherungZuNeu>(FremdeSicherung(
            migrationen: [.. Datenbank.Migrationen, "CREATE TABLE zukunft(x);"]));

    [Fact]
    public void Neueres_Format_ist_zu_neu() =>
        WirdAbgelehnt<SicherungZuNeu>(Gebastelt(zip =>
            Lege(zip, "inhalt.json", """{ "format": 2, "ganzAnders": true }"""u8.ToArray())));

    [Fact]
    public void Aeltere_Sicherung_wird_angehoben()
    {
        var sicherung = FremdeSicherung(migrationen: [.. Datenbank.Migrationen.Take(2)]);
        AktuellerStand();

        Assert.Equal(2, _wiederherstellung.Pruefe(sicherung, Passwort).SchemaVersion);
        _wiederherstellung.StelleWiederHer(sicherung, Passwort, _daten);

        Assert.Equal((long)Datenbank.Migrationen.Count, Testordner.Sql(Db(_daten), "PRAGMA user_version"));
        Assert.Equal(0L, Testordner.Sql(Db(_daten), "SELECT count(*) FROM verbindungen"));
        // Die Sicherung selbst ist die Kopie, eine zweite daneben wäre nur eine unverschlüsselte mehr.
        Assert.False(Directory.Exists(Path.Combine(_daten, Altkopien.UmstellungName)));
    }

    [Fact]
    public void Geraetestand_und_Aenderungen_kommen_zurueck()
    {
        Geraetestand stand;
        Aenderung aenderung;
        string sicherung;
        using (var db = Datenbank.Oeffne(Db(_ordner.Datei("quelle"))))
        {
            Fuelle(db, "gesichert");
            stand = AenderungsbuchTests.Stand(new AnlagenSpeicher(db).Alle().Single().Id);
            aenderung = AenderungsbuchTests.Aenderung(stand);
            new Aenderungsbuch(db).Beginne(stand, aenderung);
            sicherung = Sichere(db);
        }

        _wiederherstellung.StelleWiederHer(sicherung, Passwort, _daten);

        using var neu = Datenbank.Oeffne(Db(_daten));
        Assert.Equivalent(aenderung, Assert.Single(new Aenderungsbuch(neu).Alle()), strict: true);
        Assert.Equivalent(stand, new Aenderungsbuch(neu).Stand(stand.Id), strict: true);
    }

    [Fact]
    public void Kunden_Zuordnung_und_Protokolle_kommen_zurueck()
    {
        var kunde = new Kunde(Guid.NewGuid(), "Familie Beispiel", "Musterweg 1", "", "", "");
        var eintrag = Guid.NewGuid();
        Guid anlage;
        string sicherung;
        using (var db = Datenbank.Oeffne(Db(_ordner.Datei("quelle"))))
        {
            Fuelle(db, "gesichert");
            anlage = new AnlagenSpeicher(db).Alle().Single().Id;
            new KundenSpeicher(db).Speichere(kunde);
            new KundenSpeicher(db).OrdneZu(anlage, kunde.Id);
            new VerlaufSpeicher(db).SpeichereProtokoll(new Verlaufseintrag(eintrag, null, anlage,
                Verlaufsart.Einstellprotokoll, Jetzt, "", "protokoll.pdf"), [37, 80, 68, 70]);
            sicherung = Sichere(db);
        }

        _wiederherstellung.StelleWiederHer(sicherung, Passwort, _daten);

        using var neu = Datenbank.Oeffne(Db(_daten));
        Assert.Equal([kunde], new KundenSpeicher(neu).Alle());
        Assert.Equal(kunde.Id, new KundenSpeicher(neu).Zuordnung()[anlage]);
        Assert.Equal(eintrag, Assert.Single(new VerlaufSpeicher(neu).Kunde(kunde.Id)).Id);
        Assert.Equal([37, 80, 68, 70], new VerlaufSpeicher(neu).Pdf(eintrag));
    }

    [Fact]
    public void Alter_Stand_wird_gesichert()
    {
        AktuellerStand();
        var fotos = Abbild(Path.Combine(_daten, "fotos"));
        var sicherung = FremdeSicherung();

        _wiederherstellung.StelleWiederHer(sicherung, Passwort, _daten);

        Assert.Equal("gesichert", Anlagenname(_daten));
        Assert.Single(Abbild(Path.Combine(_daten, "fotos")));
        var stand = Assert.Single(Staende());
        Assert.Equal("2026-06-15_120000", Path.GetFileName(stand));
        Assert.Equal("aktuell", Anlagenname(stand));
        Assert.Equal("delete", Testordner.Sql(Db(stand), "PRAGMA journal_mode"));
        Assert.Equal(fotos, Abbild(Path.Combine(stand, "fotos")));
        // Passwort und fremde Dateien bleiben.
        Assert.Equal("tresor", File.ReadAllText(Path.Combine(_daten, "sicherung.tresor")));
        Assert.Equal("fremde Datei", File.ReadAllText(Path.Combine(_daten, "notiz.txt")));
        KeineReste(_daten);
    }

    [Fact]
    public void Die_neuesten_3_Staende_bleiben()
    {
        var sicherung = FremdeSicherung();
        AktuellerStand();
        _wiederherstellung.StelleWiederHer(sicherung, Passwort, _daten);
        _wiederherstellung.StelleWiederHer(sicherung, Passwort, _daten); // gleiche Sekunde
        Directory.CreateDirectory(Path.Combine(_daten, "vor-wiederherstellung", "von Hand"));
        _uhr.Zeit = Jetzt.AddDays(1);
        _wiederherstellung.StelleWiederHer(sicherung, Passwort, _daten);
        _uhr.Zeit = Jetzt.AddYears(-20); // verstellte Uhr
        _wiederherstellung.StelleWiederHer(sicherung, Passwort, _daten);

        Assert.Equal(["2006-06-15_120000", "2026-06-15_120001", "2026-06-16_120000", "von Hand"],
            Staende().Select(p => Path.GetFileName(p)));
    }

    [Fact]
    public void Fehlende_Fotos_werden_vorher_genannt()
    {
        string sicherung;
        using (var db = Datenbank.Oeffne(Db(_ordner.Datei("anderer"))))
        {
            Fuelle(db, "gesichert", fotos: 3);
            foreach (var foto in Directory.GetFiles(_ordner.Datei(Path.Combine("anderer", "fotos"))).Take(2))
                File.Delete(foto);
            sicherung = new Sicherung(db, _ordner.Datei(Path.Combine("anderer", "fotos")), _uhr)
                .Erstelle(_ziel, Passwort).Pfad!;
        }

        Assert.Equal(2, _wiederherstellung.Pruefe(sicherung, Passwort).FehlendeFotos);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Einstellungen_dieses_Rechners_bleiben(bool vorhanden)
    {
        AktuellerStand();
        string sicherung;
        using (var db = Datenbank.Oeffne(Db(_ordner.Datei("anderer"))))
        {
            Fuelle(db, "gesichert");
            new Einstellungen(db).Setze("sonst", "gesichert");
            foreach (var schluessel in VomRechner)
                new Einstellungen(db).Setze(schluessel, "vom anderen");
            Sichere(db); // merkt Ordner und Zeit
            sicherung = Sichere(db);
        }
        if (vorhanden)
        {
            using var db = Datenbank.Oeffne(Db(_daten));
            foreach (var schluessel in VomRechner)
                new Einstellungen(db).Setze(schluessel, "von hier");
            new Einstellungen(db).Setze(Sicherung.SchluesselZielordner, "D:\\Hier");
            new Einstellungen(db).Setze(Sicherung.SchluesselLetzteSicherung, "2026-01-01T00:00:00.0000000+01:00");
        }

        _wiederherstellung.StelleWiederHer(sicherung, Passwort, _daten);

        using var neu = Datenbank.Oeffne(Db(_daten));
        var einstellungen = new Einstellungen(neu);
        Assert.Equal("gesichert", einstellungen.Lies("sonst"));
        Assert.Equal(vorhanden ? "D:\\Hier" : _ziel, einstellungen.Lies(Sicherung.SchluesselZielordner));
        Assert.Equal(vorhanden ? "2026-01-01T00:00:00.0000000+01:00" : null,
            einstellungen.Lies(Sicherung.SchluesselLetzteSicherung));
        Assert.All(VomRechner, s => Assert.Equal(vorhanden ? "von hier" : null, einstellungen.Lies(s)));
    }

    // Schlüssel der App, siehe Backupdienst.
    private static readonly string[] VomRechner =
        ["sicherung.tresor-gilt", "sicherung.automatisch", "sicherung.stand"];

    [Fact]
    public void Beschaedigte_aktuelle_Datenbank_wird_roh_gesichert()
    {
        AktuellerStand();
        var kaputt = "keine Datenbank, nur Text"u8.ToArray();
        File.WriteAllBytes(Db(_daten), kaputt);
        File.WriteAllBytes(Db(_daten) + "-wal", [1, 2, 3]);

        _wiederherstellung.StelleWiederHer(FremdeSicherung(), Passwort, _daten);

        Assert.Equal("gesichert", Anlagenname(_daten));
        var stand = Assert.Single(Staende());
        Assert.Equal(kaputt, File.ReadAllBytes(Db(stand)));
        Assert.Equal([1, 2, 3], File.ReadAllBytes(Db(stand) + "-wal"));
        Assert.Equal(2, Abbild(Path.Combine(stand, "fotos")).Count);
        KeineReste(_daten);
    }

    [Fact]
    public void Teilweise_beschaedigte_Datenbank_wird_roh_gesichert()
    {
        AktuellerStand();
        var daten = File.ReadAllBytes(Db(_daten));
        Array.Clear(daten, 4096, daten.Length - 4096);
        File.WriteAllBytes(Db(_daten), daten);

        _wiederherstellung.StelleWiederHer(FremdeSicherung(), Passwort, _daten);

        Assert.Equal("gesichert", Anlagenname(_daten));
        Assert.Equal(daten, File.ReadAllBytes(Db(Assert.Single(Staende()))));
    }

    [Fact]
    public void Fehlende_Datenbank_mit_Fotos_und_Resten()
    {
        AktuellerStand();
        File.Delete(Db(_daten));
        File.WriteAllBytes(Db(_daten) + "-journal", [9, 9]);

        _wiederherstellung.StelleWiederHer(FremdeSicherung(), Passwort, _daten);

        Assert.Equal("gesichert", Anlagenname(_daten));
        Assert.False(File.Exists(Db(_daten) + "-journal"));
        var stand = Assert.Single(Staende());
        Assert.False(File.Exists(Db(stand)));
        Assert.Equal([9, 9], File.ReadAllBytes(Db(stand) + "-journal"));
        Assert.Equal(2, Abbild(Path.Combine(stand, "fotos")).Count);
    }

    // Nach einem Absturz steckt das Neuste noch im WAL.
    [Fact]
    public void Daten_im_WAL_kommen_in_den_gesicherten_Stand()
    {
        using (var db = Datenbank.Oeffne(_ordner.Datei()))
        {
            Fuelle(db, "nur im WAL");
            var kopie = _ordner.Stromausfall(_ordner.Datei());
            Directory.CreateDirectory(_daten);
            foreach (var endung in new[] { "", "-wal", "-shm" })
                File.Move(kopie + endung, Db(_daten) + endung);
        }

        _wiederherstellung.StelleWiederHer(FremdeSicherung(), Passwort, _daten);

        Assert.Equal("gesichert", Anlagenname(_daten));
        Assert.Equal("nur im WAL", Anlagenname(Assert.Single(Staende())));
        KeineReste(_daten);
    }

    [Fact]
    public void Offene_Datenbank_wird_gemeldet_und_nichts_veraendert()
    {
        var sicherung = FremdeSicherung();
        AktuellerStand();
        using var offen = Datenbank.Oeffne(Db(_daten));
        Assert.Equal("aktuell", new Einstellungen(offen).Lies("sonst"));

        var fehler = Assert.Throws<WiederherstellungFehler>(() =>
            _wiederherstellung.StelleWiederHer(sicherung, Passwort, _daten));

        Assert.Contains("in Gebrauch", fehler.Message);
        Assert.Empty(Staende());
        Assert.Empty(Directory.GetFileSystemEntries(_daten, "wiederherstellung*"));
        new Einstellungen(offen).Setze("sonst", "geht noch");
        Assert.Equal("aktuell", Assert.Single(new AnlagenSpeicher(offen).Alle()).Name);
    }

    [Fact]
    public void Offenes_Foto_wird_gemeldet_und_nichts_veraendert()
    {
        var sicherung = FremdeSicherung();
        AktuellerStand();
        var vorher = Abbild(_daten);
        var foto = Directory.GetFiles(Path.Combine(_daten, "fotos"))[0];

        using (new FileStream(foto, FileMode.Open, FileAccess.Read, FileShare.Read))
        {
            var fehler = Assert.Throws<WiederherstellungFehler>(() =>
                _wiederherstellung.StelleWiederHer(sicherung, Passwort, _daten));
            Assert.Contains("in Gebrauch", fehler.Message);
        }

        Assert.Equal(vorher, Abbild(_daten));
    }

    [Fact]
    public void Zu_wenig_Platz_wird_vorher_gemeldet()
    {
        var sicherung = FremdeSicherung();
        AktuellerStand();
        var vorher = Abbild(_daten);
        _wiederherstellung.FreierPlatz = _ => 1_000_000;

        var fehler = Assert.Throws<WiederherstellungFehler>(() =>
            _wiederherstellung.StelleWiederHer(sicherung, Passwort, _daten));

        Assert.Contains("zu wenig Platz", fehler.Message);
        Assert.Equal(vorher, Abbild(_daten));
    }

    [Fact]
    public void Abgelehnter_Lauf_laesst_auch_das_WAL_unberuehrt()
    {
        using (var db = Datenbank.Oeffne(_ordner.Datei()))
        {
            Fuelle(db, "nur im WAL");
            var kopie = _ordner.Stromausfall(_ordner.Datei());
            Directory.CreateDirectory(_daten);
            foreach (var endung in new[] { "", "-wal" })
                File.Move(kopie + endung, Db(_daten) + endung);
        }
        var vorher = Abbild(_daten);
        _wiederherstellung.FreierPlatz = _ => 0;

        Assert.Throws<WiederherstellungFehler>(() =>
            _wiederherstellung.StelleWiederHer(FremdeSicherung(), Passwort, _daten));

        Assert.Equal(vorher, Abbild(_daten));
    }

    // ---- Stromausfall ----

    // Das Abbild des Datenordners an einem Haltepunkt ist genau das, was nach einem Stromausfall da wäre.
    private string Kopie(string ordner)
    {
        var ziel = _ordner.Datei("ausfall-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(ziel);
        foreach (var unter in Directory.GetDirectories(ordner, "*", SearchOption.AllDirectories))
            Directory.CreateDirectory(Path.Combine(ziel, Path.GetRelativePath(ordner, unter)));
        foreach (var pfad in Directory.GetFiles(ordner, "*", SearchOption.AllDirectories))
        {
            if (!pfad.EndsWith(".sperre", StringComparison.Ordinal))
                File.Copy(pfad, Path.Combine(ziel, Path.GetRelativePath(ordner, pfad)));
        }
        return ziel;
    }

    // Setzt fort und prüft: ganz alt oder ganz neu, nichts Entschlüsseltes übrig.
    private static bool IstNeuNachFortsetzen(string ordner, IDictionary<string, string> alt,
        IDictionary<string, string> neu, string stelle)
    {
        Wiederherstellung.SetzeFort(ordner);
        var bild = Abbild(ordner, mitVorher: false);
        Assert.True(bild.SequenceEqual(alt) || bild.SequenceEqual(neu), $"Weder alt noch neu nach «{stelle}»");
        using (Datenbank.Oeffne(Db(ordner))) { }
        return bild.SequenceEqual(neu);
    }

    [Fact]
    public void Stromausfall_an_jeder_Stelle_ergibt_ganz_alt_oder_ganz_neu()
    {
        AktuellerStand();
        File.WriteAllBytes(Db(_daten) + "-journal", []); // damit auch ein Rest von SQLite mitwandert
        var alt = Abbild(_daten);
        var ausfaelle = new List<(string Stelle, string Ordner)>();
        _wiederherstellung.Haltepunkt = stelle => ausfaelle.Add((stelle, Kopie(_daten)));

        _wiederherstellung.StelleWiederHer(FremdeSicherung(), Passwort, _daten);

        var neu = Abbild(_daten, mitVorher: false);
        Assert.Equal("gesichert", Anlagenname(_daten));
        Assert.Equal(
        [
            "Stand kopiert", "ausgepackt", "Stand abgelegt", "Marke zurueck", "daten.db nach alt",
            "daten.db-journal nach alt", "fotos nach alt", "Marke fertigstellen", "daten.db nach daten",
            "fotos nach daten", "Marke geloescht", "Aufraeumen",
        ], ausfaelle.Select(a => a.Stelle));

        var ergebnis = new List<bool>();
        foreach (var (stelle, ordner) in ausfaelle)
        {
            if (stelle.StartsWith("Marke", StringComparison.Ordinal) && stelle != "Marke geloescht")
                Assert.Throws<WiederherstellungFehler>(() => Datenbank.Oeffne(Db(ordner)));

            // Fällt der Strom auch beim Fortsetzen wieder aus, gilt dasselbe.
            var nochmals = new List<string>();
            var zweiter = Kopie(ordner);
            Wiederherstellung.SetzeFort(zweiter, _ => nochmals.Add(Kopie(zweiter)));

            var istNeu = IstNeuNachFortsetzen(ordner, alt, neu, stelle);
            Assert.All(nochmals, o => Assert.Equal(istNeu, IstNeuNachFortsetzen(o, alt, neu, stelle + " zweimal")));
            ergebnis.Add(istNeu);
        }
        // Ab der zweiten Marke gilt der neue Stand, vorher der alte.
        Assert.Equal([.. Enumerable.Repeat(false, 7), .. Enumerable.Repeat(true, 5)], ergebnis);
    }

    [Theory]
    [InlineData("Stand kopiert")]
    [InlineData("ausgepackt")]
    [InlineData("Stand abgelegt")]
    [InlineData("Marke zurueck")]
    [InlineData("daten.db nach alt")]
    [InlineData("fotos nach alt")]
    [InlineData("Marke fertigstellen")]
    [InlineData("daten.db nach daten")]
    [InlineData("fotos nach daten")]
    public void Fehler_an_jeder_Stelle_holt_den_alten_Stand_zurueck(string fehlerstelle)
    {
        AktuellerStand();
        var alt = Abbild(_daten);
        var sicherung = FremdeSicherung();
        var ausfaelle = new List<(string Stelle, string Ordner)>();
        var gescheitert = false;
        _wiederherstellung.Haltepunkt = stelle =>
        {
            if (gescheitert)
                ausfaelle.Add((stelle, Kopie(_daten))); // Stromausfall mitten im Zurückholen
            else if (stelle == fehlerstelle)
            {
                gescheitert = true;
                throw new IOException("Testfehler");
            }
        };

        Assert.Throws<WiederherstellungFehler>(() =>
            _wiederherstellung.StelleWiederHer(sicherung, Passwort, _daten));

        Assert.True(gescheitert);
        Assert.Equal(alt, Abbild(_daten));
        KeineReste(_daten);
        _wiederherstellung.Haltepunkt = null;
        _wiederherstellung.StelleWiederHer(sicherung, Passwort, _daten);
        var neu = Abbild(_daten, mitVorher: false);
        foreach (var (stelle, ordner) in ausfaelle)
            IstNeuNachFortsetzen(ordner, alt, neu, stelle);
    }

    [Fact]
    public void Scheitert_auch_das_Zurueckholen_bleibt_alles_fuer_den_naechsten_Start()
    {
        AktuellerStand();
        var alt = Abbild(_daten);
        _wiederherstellung.Haltepunkt = stelle =>
        {
            // Beim Zurückholen ist die Datenbank schon da, die Fotos liegen noch im Arbeitsordner.
            if (stelle is "fotos nach alt" or "daten.db nach daten")
                throw new IOException("Testfehler");
        };

        var fehler = Assert.Throws<WiederherstellungFehler>(() =>
            _wiederherstellung.StelleWiederHer(FremdeSicherung(), Passwort, _daten));

        Assert.Contains("neu starten", fehler.Message);
        Assert.Contains("gilt der bisherige Stand", fehler.Message);
        Assert.Throws<WiederherstellungFehler>(() => Datenbank.Oeffne(Db(_daten)));
        Assert.Single(Staende());
        Wiederherstellung.SetzeFort(_daten);
        Assert.Equal(alt, Abbild(_daten, mitVorher: false));
    }

    // ---- Reste im Arbeitsordner ----

    private static void NichtLoeschbar(string stelle)
    {
        if (stelle == "Aufraeumen")
            throw new IOException("Testfehler");
    }

    [Fact]
    public void Nicht_loeschbare_Reste_sperren_die_App_nicht_aus()
    {
        AktuellerStand();
        var sicherung = FremdeSicherung();
        _wiederherstellung.Haltepunkt = NichtLoeschbar;
        _wiederherstellung.StelleWiederHer(sicherung, Passwort, _daten);
        Assert.Equal("gesichert", Anlagenname(_daten));
        Assert.NotEmpty(Directory.GetFiles(Path.Combine(_daten, "wiederherstellung-arbeit"), "*",
            SearchOption.AllDirectories));
        var vorher = Abbild(_daten);

        // Ein zweiter Lauf fängt gar nicht erst an.
        var fehler = Assert.Throws<WiederherstellungFehler>(() =>
            _wiederherstellung.StelleWiederHer(sicherung, Passwort, _daten));
        Assert.Contains("Reste", fehler.Message);
        Assert.Equal(vorher, Abbild(_daten));

        // Der Start versucht es wieder, meldet den Rest und lässt die App trotzdem auf.
        Wiederherstellung.SetzeFort(_daten, NichtLoeschbar);
        Assert.Contains("wiederherstellung-arbeit", Wiederherstellung.Aufraeumrest(_daten));
        using (Datenbank.Oeffne(Db(_daten))) { }

        Wiederherstellung.SetzeFort(_daten);
        Assert.Null(Wiederherstellung.Aufraeumrest(_daten));
        KeineReste(_daten);
        _wiederherstellung.Haltepunkt = null;
        _wiederherstellung.StelleWiederHer(sicherung, Passwort, _daten);
        Assert.Equal("gesichert", Anlagenname(_daten));
    }

    // Mit einer wirklich offenen Datei. Nur Windows lässt sie dann nicht löschen.
    [Fact]
    public void Offenes_altes_Foto_wird_beim_naechsten_Start_geloescht()
    {
        AktuellerStand();
        FileStream? offen = null;
        _wiederherstellung.Haltepunkt = stelle =>
        {
            if (stelle == "Marke geloescht")
                offen = File.OpenRead(Directory.GetFiles(
                    Path.Combine(_daten, "wiederherstellung-arbeit", "alt", "fotos"))[0]);
        };

        _wiederherstellung.StelleWiederHer(FremdeSicherung(), Passwort, _daten);

        Assert.Equal("gesichert", Anlagenname(_daten));
        using (offen)
            Assert.Equal(OperatingSystem.IsWindows(), Wiederherstellung.Aufraeumrest(_daten) is not null);
        Wiederherstellung.SetzeFort(_daten);
        Assert.Null(Wiederherstellung.Aufraeumrest(_daten));
        KeineReste(_daten);
    }

    [Theory]
    [InlineData("daten.db")]
    [InlineData("daten.db-wal")]
    [InlineData("fotos")]
    public void Tausch_beginnt_nie_mit_Resten(string rest)
    {
        AktuellerStand();
        var tausch = new Datentausch(_daten);
        Directory.CreateDirectory(Path.Combine(tausch.Neu, "fotos"));
        File.WriteAllText(Path.Combine(tausch.Neu, "daten.db"), "neu");
        Directory.CreateDirectory(Path.Combine(tausch.Arbeit, "alt"));
        File.WriteAllText(Path.Combine(tausch.Arbeit, "alt", rest), "Rest");
        var vorher = Abbild(_daten);

        Assert.Throws<WiederherstellungFehler>(tausch.Tausche);

        Assert.Equal(vorher, Abbild(_daten));
        Assert.False(Datentausch.IstUnterbrochen(_daten));
    }

    [Fact]
    public void Fremdes_WAL_im_Arbeitsordner_kommt_nie_neben_die_Datenbank()
    {
        AktuellerStand();
        var alt = Abbild(_daten);
        var gescheitert = false;
        _wiederherstellung.Haltepunkt = stelle =>
        {
            if (stelle != "fotos nach alt" || gescheitert)
                return;
            gescheitert = true;
            File.WriteAllText(Path.Combine(_daten, "wiederherstellung-arbeit", "alt", "daten.db-wal"), "fremd");
            throw new IOException("Testfehler");
        };

        Assert.Throws<WiederherstellungFehler>(() =>
            _wiederherstellung.StelleWiederHer(FremdeSicherung(), Passwort, _daten));

        Assert.True(gescheitert);
        Assert.Equal(alt, Abbild(_daten, mitVorher: false));
        Assert.Equal("fremd", File.ReadAllText(
            Path.Combine(_daten, "vor-wiederherstellung", "doppelt-1", "daten.db-wal")));
    }

    [Fact]
    public void Festgefahrener_Stand_der_ersten_Fassung_kommt_wieder_frei()
    {
        AktuellerStand();
        var aktuell = Abbild(_daten);
        var rest = Path.Combine(_daten, "wiederherstellung-arbeit", "alt");
        Directory.CreateDirectory(Path.Combine(rest, "fotos"));
        File.WriteAllText(Path.Combine(rest, "fotos", "x.jpg"), "Foto von früher");
        File.WriteAllText(Path.Combine(rest, "daten.db-wal"), "WAL von früher");
        File.WriteAllText(Path.Combine(_daten, "wiederherstellung-zurueck.marke"),
            "Eine Wiederherstellung läuft. Diese Datei nicht löschen, die App braucht sie.");

        Wiederherstellung.SetzeFort(_daten);

        Assert.Equal(aktuell, Abbild(_daten, mitVorher: false));
        Assert.Equal(["daten.db-wal", "fotos/x.jpg"],
            Abbild(Path.Combine(_daten, "vor-wiederherstellung", "doppelt-1")).Keys);
        using (Datenbank.Oeffne(Db(_daten))) { }
    }

    [Theory]
    [InlineData("fotos nach alt")]
    [InlineData("daten.db nach daten")]
    public void Fehlt_der_Arbeitsordner_startet_die_App_nicht_leer(string stelle)
    {
        AktuellerStand();
        var ausfall = "";
        _wiederherstellung.Haltepunkt = s => ausfall = s == stelle ? Kopie(_daten) : ausfall;
        _wiederherstellung.StelleWiederHer(FremdeSicherung(), Passwort, _daten);
        Directory.Delete(Path.Combine(ausfall, "wiederherstellung-arbeit"), recursive: true);
        var vorher = Abbild(ausfall);

        for (var i = 0; i < 2; i++)
        {
            var fehler = Assert.Throws<WiederherstellungFehler>(() => Wiederherstellung.SetzeFort(ausfall));
            Assert.Contains(Path.Combine("vor-wiederherstellung", "2026-06-15_120000"), fehler.Message);
            Assert.Equal(vorher, Abbild(ausfall));
        }

        // So, wie es die Meldung sagt.
        var stand = Path.Combine(ausfall, "vor-wiederherstellung", "2026-06-15_120000");
        File.Copy(Db(stand), Db(ausfall), overwrite: true);
        Directory.CreateDirectory(Path.Combine(ausfall, "fotos"));
        foreach (var foto in Directory.GetFiles(Path.Combine(stand, "fotos")))
            File.Copy(foto, Path.Combine(ausfall, "fotos", Path.GetFileName(foto)));
        Wiederherstellung.SetzeFort(ausfall);
        Assert.Equal("aktuell", Anlagenname(ausfall));
    }

    [Fact]
    public void Ohne_frueheren_Stand_haelt_ein_Abbruch_niemanden_auf()
    {
        var ausfall = "";
        _wiederherstellung.Haltepunkt = s => ausfall = s == "Marke zurueck" ? Kopie(_daten) : ausfall;
        _wiederherstellung.StelleWiederHer(FremdeSicherung(), Passwort, _daten);

        Wiederherstellung.SetzeFort(ausfall);

        Assert.Empty(Directory.GetFileSystemEntries(ausfall));
    }

    [Fact]
    public void Schreibgeschuetzte_Fotos_werden_mitgenommen_und_weggeraeumt()
    {
        AktuellerStand();
        foreach (var foto in Directory.GetFiles(Path.Combine(_daten, "fotos")))
            File.SetAttributes(foto, FileAttributes.ReadOnly);

        _wiederherstellung.StelleWiederHer(FremdeSicherung(), Passwort, _daten);

        KeineReste(_daten);
        Assert.Null(Wiederherstellung.Aufraeumrest(_daten));
    }

    [Fact]
    public void Scheitert_das_Zurueckholen_nach_der_zweiten_Marke_gilt_der_neue_Stand()
    {
        AktuellerStand();
        _wiederherstellung.Haltepunkt = stelle =>
        {
            if (stelle is "fotos nach daten" or "fotos nach neu" or "daten.db nach neu")
                throw new IOException("Testfehler");
        };

        var fehler = Assert.Throws<WiederherstellungFehler>(() =>
            _wiederherstellung.StelleWiederHer(FremdeSicherung(), Passwort, _daten));

        Assert.Contains("gilt der wiederhergestellte Stand", fehler.Message);
        Wiederherstellung.SetzeFort(_daten);
        Assert.Equal("gesichert", Anlagenname(_daten));
        Assert.Equal("aktuell", Anlagenname(Assert.Single(Staende())));
    }

    [Fact]
    public void Verworfene_Kopie_liegt_nie_halb_unter_gueltigem_Namen()
    {
        AktuellerStand();
        string[]? staende = null, verworfen = null;
        _wiederherstellung.Haltepunkt = stelle =>
        {
            if (stelle == "Marke zurueck")
                throw new IOException("Testfehler");
            if (stelle == "Aufraeumen")
            {
                // Hier wird erst gelöscht: Unter dem gültigen Namen ist da schon nichts mehr.
                staende = Staende();
                verworfen = Directory.GetDirectories(Path.Combine(_daten, "wiederherstellung-arbeit"), "weg-*");
                throw new IOException("Testfehler");
            }
        };

        Assert.Throws<WiederherstellungFehler>(() =>
            _wiederherstellung.StelleWiederHer(FremdeSicherung(), Passwort, _daten));

        Assert.Empty(staende!);
        Assert.Single(verworfen!);
    }

    [Fact]
    public void Doppelt_vorhandene_Dateien_werden_nie_ueberschrieben()
    {
        AktuellerStand();
        var ausfall = "";
        _wiederherstellung.Haltepunkt = stelle =>
        {
            if (stelle == "Marke fertigstellen")
                ausfall = Kopie(_daten);
        };
        _wiederherstellung.StelleWiederHer(FremdeSicherung(), Passwort, _daten);
        File.WriteAllText(Db(ausfall), "von fremder Hand");
        var vorher = Abbild(ausfall);

        Assert.Throws<WiederherstellungFehler>(() => Wiederherstellung.SetzeFort(ausfall));

        Assert.Equal(vorher, Abbild(ausfall));
    }

    [Fact]
    public void Laufende_Wiederherstellung_wird_nicht_gestoert()
    {
        AktuellerStand();
        var versuche = 0;
        _wiederherstellung.Haltepunkt = _ =>
        {
            versuche++;
            Assert.Throws<WiederherstellungFehler>(() => Wiederherstellung.SetzeFort(_daten));
        };

        _wiederherstellung.StelleWiederHer(FremdeSicherung(), Passwort, _daten);

        Assert.True(versuche > 5);
        Assert.Equal("gesichert", Anlagenname(_daten));
    }

    [Fact]
    public void Fortsetzen_ohne_Anlass_aendert_nichts()
    {
        Wiederherstellung.SetzeFort(_daten);
        Assert.False(Directory.Exists(_daten));

        AktuellerStand();
        var vorher = Abbild(_daten);
        Wiederherstellung.SetzeFort(_daten);
        Assert.Equal(vorher, Abbild(_daten));
    }
}
