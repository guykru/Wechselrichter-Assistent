using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using WrAssistent.Kern;
using static WrAssistent.Daten.Tests.Testbilder;

namespace WrAssistent.Daten.Tests;

public sealed class SicherungTests : IDisposable
{
    private const string Passwort = "nur-zum-Testen-ü";

    private readonly Testordner _ordner = new();
    private readonly Datenbank _db;
    private readonly AnlagenSpeicher _anlagen;
    private readonly Einstellungen _einstellungen;
    private readonly Uhr _uhr = new();
    private readonly Sicherung _sicherung;
    private readonly string _ziel;
    private readonly string _fotoOrdner;

    public SicherungTests()
    {
        _db = Datenbank.Oeffne(_ordner.Datei());
        _anlagen = new AnlagenSpeicher(_db);
        _einstellungen = new Einstellungen(_db);
        _fotoOrdner = _ordner.Datei("fotos");
        _sicherung = new Sicherung(_db, _fotoOrdner, _uhr);
        _ziel = _ordner.Datei("ziel");
        Directory.CreateDirectory(_ziel);
    }

    public void Dispose()
    {
        _db.Dispose();
        _ordner.Dispose();
    }

    // Stellbare Uhr mit fester Zeitzone UTC+2.
    private sealed class Uhr : TimeProvider
    {
        public DateTimeOffset Jetzt { get; set; } = new(2026, 6, 15, 10, 0, 0, TimeSpan.Zero);

        public override DateTimeOffset GetUtcNow() => Jetzt;

        public override TimeZoneInfo LocalTimeZone { get; } =
            TimeZoneInfo.CreateCustomTimeZone("Test", TimeSpan.FromHours(2), "Test", "Test");
    }

    private Anlage Anlage(string name = "Testanlage")
    {
        var anlage = new Anlage(Guid.NewGuid(), name, "Musterdorf", Anlagenart.Neu,
            new Eckdaten("m", "b", 1, 400, null, false, false), "", "", "", _uhr.Jetzt);
        _anlagen.Speichere(anlage);
        return anlage;
    }

    private Foto Foto(Guid anlageId)
    {
        var quelle = _ordner.Datei("quelle.jpg");
        File.WriteAllBytes(quelle, Jpeg());
        return new FotoSpeicher(_db).Importiere(anlageId, "typenschild", quelle);
    }

    private SicherungsErgebnis Erfolgreich()
    {
        var ergebnis = _sicherung.Erstelle(_ziel, Passwort);
        Assert.True(ergebnis.Erfolg, ergebnis.Fehler);
        return ergebnis;
    }

    private string[] Dateien() => Directory.GetFiles(_ziel).Select(p => Path.GetFileName(p)).Order().ToArray();

    // Entschlüsselt wie in docs/sicherung-format.md beschrieben, ohne den Code der App.
    private static ZipArchive Oeffne(string pfad, string passwort)
    {
        var datei = File.ReadAllBytes(pfad);
        Assert.Equal("WRS1"u8.ToArray(), datei[..4]);
        var schluessel = Rfc2898DeriveBytes.Pbkdf2(Encoding.UTF8.GetBytes(passwort), datei.AsSpan(4, 16),
            600_000, HashAlgorithmName.SHA256, 32);
        var klar = new byte[datei.Length - 32 - 16];
        using var aes = new AesGcm(schluessel, 16);
        aes.Decrypt(datei.AsSpan(20, 12), datei.AsSpan(32, klar.Length), datei.AsSpan(datei.Length - 16), klar,
            datei.AsSpan(0, 32));
        return new ZipArchive(new MemoryStream(klar), ZipArchiveMode.Read);
    }

    private static byte[] Inhalt(ZipArchive zip, string name)
    {
        using var strom = zip.GetEntry(name)!.Open();
        var kopie = new MemoryStream();
        strom.CopyTo(kopie);
        return kopie.ToArray();
    }

    [Fact]
    public void Sicherung_ist_verschluesselt()
    {
        Anlage("Unverwechselbarer Anlagenname");

        var datei = File.ReadAllBytes(Erfolgreich().Pfad!);

        Assert.Equal(-1, datei.AsSpan().IndexOf("Unverwechselbarer"u8));
        Assert.Equal(-1, datei.AsSpan().IndexOf("daten.db"u8));
        Assert.Equal("WRS1"u8.ToArray(), datei[..4]);
    }

    [Fact]
    public void Sicherung_wird_geprueft()
    {
        for (var i = 0; i < 3; i++)
            Anlage();

        var ergebnis = Erfolgreich();

        Assert.Equal(3, ergebnis.Anlagen);
        Assert.Null(ergebnis.Fehler);
        Assert.Null(ergebnis.Warnungen);
        Assert.Equal(Path.Combine(_ziel, $"wra-20260615-120000-anlagen-{ergebnis.Anlagen}.wrsicherung"), ergebnis.Pfad);
        Assert.Equal([Path.GetFileName(ergebnis.Pfad!)], Dateien());
        Assert.Equal(_ziel, _einstellungen.Lies(Sicherung.SchluesselZielordner));
        Assert.Equal("2026-06-15T12:00:00.0000000+02:00",
            _einstellungen.Lies(Sicherung.SchluesselLetzteSicherung));
        Assert.Empty(Directory.GetDirectories(Path.GetDirectoryName(_ordner.Datei())!, "sicherung-arbeit-*"));
    }

    [Fact]
    public void Inhalt_ist_vollstaendig_und_ohne_Passwortdatei()
    {
        var anlage = Anlage("Haus Müller");
        var foto = Foto(anlage.Id);
        File.WriteAllText(_ordner.Datei("sicherung.tresor"), "geheim");
        File.WriteAllText(Path.Combine(_fotoOrdner, "verwaist.jpg"), "ohne Eintrag");

        using var zip = Oeffne(Erfolgreich().Pfad!, Passwort);

        Assert.Equal(["daten.db", "fotos/" + foto.Dateiname, "inhalt.json"],
            zip.Entries.Select(e => e.FullName).Order(StringComparer.Ordinal));
        Assert.Equal(Jpeg(), Inhalt(zip, "fotos/" + foto.Dateiname));
        using var json = JsonDocument.Parse(Inhalt(zip, "inhalt.json"));
        var wurzel = json.RootElement;
        Assert.Equal(1, wurzel.GetProperty("format").GetInt32());
        Assert.Equal(_db.SchemaVersion, wurzel.GetProperty("schemaVersion").GetInt32());
        Assert.Equal(1, wurzel.GetProperty("anlagen").GetInt32());
        Assert.Equal(_uhr.Jetzt, wurzel.GetProperty("zeit").GetDateTimeOffset());
        foreach (var datei in wurzel.GetProperty("dateien").EnumerateArray())
        {
            var daten = Inhalt(zip, datei.GetProperty("name").GetString()!);
            Assert.Equal(daten.Length, datei.GetProperty("groesse").GetInt64());
            Assert.Equal(Convert.ToHexStringLower(SHA256.HashData(daten)), datei.GetProperty("sha256").GetString());
        }
        Assert.Equal(2, wurzel.GetProperty("dateien").GetArrayLength());

        // Die Kopie ist allein, ohne WAL, lesbar.
        var kopie = _ordner.Datei("kopie.db");
        File.WriteAllBytes(kopie, Inhalt(zip, "daten.db"));
        Assert.Equal("Haus Müller", Testordner.Sql(kopie, "SELECT name FROM anlagen"));
        Assert.Equal("delete", Testordner.Sql(kopie, "PRAGMA journal_mode"));
    }

    [Fact]
    public void Salt_und_Nonce_sind_jedes_Mal_neu()
    {
        var eins = File.ReadAllBytes(Erfolgreich().Pfad!);
        var zwei = File.ReadAllBytes(Erfolgreich().Pfad!);

        Assert.NotEqual(eins[4..20], zwei[4..20]);
        Assert.NotEqual(eins[20..32], zwei[20..32]);
    }

    [Fact]
    public void Umlaute_im_Passwort_gelten_in_jeder_Schreibweise()
    {
        var zerlegt = "Zu\u0308rich-Passwort";
        var zusammen = "Z\u00fcrich-Passwort";

        var ergebnis = _sicherung.Erstelle(_ziel, zerlegt);

        Assert.True(ergebnis.Erfolg, ergebnis.Fehler);
        using var zip = Oeffne(ergebnis.Pfad!, zusammen);
        Assert.NotNull(zip.GetEntry("inhalt.json"));
    }

    [Fact]
    public void Zielordner_fehlt()
    {
        Erfolgreich();
        var vorher = _einstellungen.Lies(Sicherung.SchluesselLetzteSicherung);
        _uhr.Jetzt = _uhr.Jetzt.AddDays(1);
        var fehlt = _ordner.Datei("stick-fehlt");

        var ergebnis = _sicherung.Erstelle(fehlt, Passwort);

        Assert.False(ergebnis.Erfolg);
        Assert.Null(ergebnis.Pfad);
        Assert.Contains(fehlt, ergebnis.Fehler);
        Assert.False(Directory.Exists(fehlt));
        Assert.Equal(vorher, _einstellungen.Lies(Sicherung.SchluesselLetzteSicherung));
        Assert.Equal(_ziel, _einstellungen.Lies(Sicherung.SchluesselZielordner));
    }

    [Theory]
    [InlineData("")]
    [InlineData("kein\0pfad")]
    public void Unbrauchbarer_Zielordner_wirft_nicht(string zielordner)
    {
        var ergebnis = _sicherung.Erstelle(zielordner, Passwort);

        Assert.False(ergebnis.Erfolg);
        Assert.Contains("fehlgeschlagen", ergebnis.Fehler);
        Assert.Contains("Ordnerpfad ist ungültig", ergebnis.Fehler);
    }

    [Fact]
    public void Alte_Arbeitsordner_werden_weggeraeumt()
    {
        // Bleibt nach einem Absturz mitten in der Sicherung liegen, samt unverschlüsselter Kopie.
        var alt = Directory.CreateDirectory(_ordner.Datei("sicherung-arbeit-alt")).FullName;
        File.WriteAllText(Path.Combine(alt, "daten.db"), "Rest");
        _uhr.Jetzt = DateTimeOffset.UtcNow.AddDays(2);

        Erfolgreich();

        Assert.False(Directory.Exists(alt));
    }

    [Fact]
    public void Eigene_alte_Reste_im_Zielordner_werden_weggeraeumt()
    {
        var rest = $"wra-{new string('a', 32)}.tmp";
        string[] fremde =
        [
            "wra-notizen.tmp", $"wra-{new string('a', 31)}.tmp", $"wra-{new string('A', 32)}x.tmp",
            $"wra-{new string('a', 32)}.tmp.txt",
        ];
        foreach (var name in fremde.Append(rest))
            File.WriteAllText(Path.Combine(_ziel, name), "Rest");
        _uhr.Jetzt = DateTimeOffset.UtcNow;
        Erfolgreich();
        Assert.True(File.Exists(Path.Combine(_ziel, rest))); // könnte noch in Arbeit sein

        _uhr.Jetzt = DateTimeOffset.UtcNow.AddDays(2);
        Erfolgreich();

        Assert.False(File.Exists(Path.Combine(_ziel, rest)));
        Assert.All(fremde, name => Assert.True(File.Exists(Path.Combine(_ziel, name))));
    }

    [Fact]
    public void Gesperrtes_Foto_ergibt_eine_Meldung()
    {
        var foto = Foto(Anlage().Id);
        // Ein Ordner anstelle der Datei lässt sich auf keinem System als Datei öffnen.
        var pfad = Path.Combine(_fotoOrdner, foto.Dateiname);
        File.Delete(pfad);
        Directory.CreateDirectory(pfad);

        var ergebnis = _sicherung.Erstelle(_ziel, Passwort);

        Assert.False(ergebnis.Erfolg);
        Assert.Contains(_ziel, ergebnis.Fehler);
        Assert.Contains(foto.Dateiname, ergebnis.Fehler);
        Assert.Contains("Testanlage", ergebnis.Fehler);
        Assert.Empty(Dateien());
        // Für die Fehlersuche, nicht für die Anzeige.
        Assert.NotNull(ergebnis.Ursache?.InnerException);
        Assert.DoesNotContain(Passwort, ergebnis.Ursache.ToString());
        Assert.DoesNotContain(nameof(ergebnis.Ursache), ergebnis.ToString());
    }

    [Fact]
    public void Geschlossene_Datenbank_am_Ende_macht_die_Sicherung_nicht_ungueltig()
    {
        Anlage();
        _sicherung.VorDerPruefung = _ => _db.Dispose(); // die App wird gerade beendet

        var ergebnis = Erfolgreich();

        Assert.Contains("Zeitpunkt", Assert.Single(ergebnis.Warnungen!));
        Assert.Single(Dateien());
    }

    [Fact]
    public void Fehlt_ein_Foto_bleiben_alle_alten_Sicherungen()
    {
        var alte = AlteSicherungen(35);
        var foto = Foto(Anlage().Id);
        File.Delete(Path.Combine(_fotoOrdner, foto.Dateiname));

        var neu = Path.GetFileName(Erfolgreich().Pfad!);

        Assert.Equal(alte.Append(neu).Order(), Dateien());
    }

    // Richtig verschlüsselt und mit stimmenden Prüfsummen, aber mit falschem Inhalt.
    private void Verfaelsche(string pfad, Func<byte[], byte[]> datenbank, int mehrAnlagen)
    {
        Dictionary<string, byte[]> inhalt;
        using (var zip = Oeffne(pfad, Passwort))
            inhalt = zip.Entries.ToDictionary(e => e.FullName, e => Inhalt(zip, e.FullName));
        var db = inhalt["daten.db"] = datenbank(inhalt["daten.db"]);
        var json = System.Text.Json.Nodes.JsonNode.Parse(inhalt["inhalt.json"])!;
        json["anlagen"] = json["anlagen"]!.GetValue<int>() + mehrAnlagen;
        json["dateien"]![0]!["groesse"] = db.Length;
        json["dateien"]![0]!["sha256"] = Convert.ToHexStringLower(SHA256.HashData(db));
        inhalt["inhalt.json"] = Encoding.UTF8.GetBytes(json.ToJsonString());

        var puffer = new MemoryStream();
        using (var zip = new ZipArchive(puffer, ZipArchiveMode.Create, leaveOpen: true))
            foreach (var (name, daten) in inhalt)
                using (var strom = zip.CreateEntry(name).Open())
                    strom.Write(daten);
        using var ziel = File.Create(pfad);
        SicherungsFormat.Verschluessle(ziel, puffer.ToArray(), Passwort);
    }

    [Theory]
    [InlineData("unverändert", null)] // Gegenprobe: Das Umpacken allein stört nicht.
    [InlineData("beschädigt", "Die Datenbank in der Sicherung ist beschädigt.")]
    [InlineData("Verzeichnis zählt falsch", "Die Anzahl der Anlagen")]
    [InlineData("Datenbank zählt falsch", "Die Anzahl der Anlagen")]
    public void Falscher_Inhalt_faellt_beim_Zuruecklesen_auf(string fall, string? meldung)
    {
        Anlage();
        _sicherung.VorDerPruefung = pfad => Verfaelsche(pfad, db =>
        {
            if (fall == "beschädigt")
                db[39] = 5; // Der Kopf behauptet fünf freie Seiten, es gibt keine.
            if (fall != "Datenbank zählt falsch")
                return db;
            var datei = _ordner.Datei("ohne-anlage.db");
            File.WriteAllBytes(datei, db);
            Testordner.Sql(datei, "DELETE FROM anlagen");
            return File.ReadAllBytes(datei);
        }, fall == "Verzeichnis zählt falsch" ? 1 : 0);

        var ergebnis = _sicherung.Erstelle(_ziel, Passwort);

        Assert.Equal(meldung is null, ergebnis.Erfolg);
        if (meldung is null)
            return;
        Assert.Contains(meldung, ergebnis.Fehler);
        Assert.Empty(Dateien());
    }

    [Fact]
    public void Fehlendes_Foto_wird_gemeldet_und_verhindert_die_Sicherung_nicht()
    {
        var anlage = Anlage("Haus Nord");
        var da = Foto(anlage.Id);
        var weg = Foto(anlage.Id);
        File.Delete(Path.Combine(_fotoOrdner, weg.Dateiname));

        var ergebnis = Erfolgreich();

        var warnung = Assert.Single(ergebnis.Warnungen!);
        Assert.Contains("Haus Nord", warnung);
        Assert.Contains(weg.Dateiname, warnung);
        using var zip = Oeffne(ergebnis.Pfad!, Passwort);
        Assert.NotNull(zip.GetEntry("fotos/" + da.Dateiname));
        Assert.Null(zip.GetEntry("fotos/" + weg.Dateiname));
        using var json = JsonDocument.Parse(Inhalt(zip, "inhalt.json"));
        Assert.Equal("fotos/" + weg.Dateiname,
            Assert.Single(json.RootElement.GetProperty("fehlend").EnumerateArray().ToArray()).GetString());
    }

    [Fact]
    public void Veraendertes_Foto_wird_gesichert_und_gemeldet()
    {
        var foto = Foto(Anlage().Id);
        File.WriteAllText(Path.Combine(_fotoOrdner, foto.Dateiname), "beschädigt");

        var warnung = Assert.Single(Erfolgreich().Warnungen!);

        Assert.Contains(foto.Dateiname, warnung);
    }

    [Fact]
    public void Zu_grosse_Sicherung_ergibt_eine_Meldung()
    {
        Foto(Anlage().Id);
        _sicherung.HoechstGroesse = 10_000;

        var ergebnis = _sicherung.Erstelle(_ziel, Passwort);

        Assert.False(ergebnis.Erfolg);
        Assert.Contains("zu gross", ergebnis.Fehler);
        Assert.Empty(Dateien());
    }

    [Fact]
    public void Viele_grosse_Fotos_werden_gesichert()
    {
        var anlage = Anlage();
        var fotos = Enumerable.Range(0, 3).Select(_ => Foto(anlage.Id)).ToList();
        var zufall = RandomNumberGenerator.GetBytes(20 * 1024 * 1024);
        foreach (var foto in fotos)
            File.WriteAllBytes(Path.Combine(_fotoOrdner, foto.Dateiname), zufall);

        using var zip = Oeffne(Erfolgreich().Pfad!, Passwort);

        Assert.Equal(zufall, Inhalt(zip, "fotos/" + fotos[2].Dateiname));
    }

    [Fact]
    public void Zwei_Sicherungen_in_derselben_Sekunde_ueberschreiben_sich_nicht()
    {
        var eins = Erfolgreich().Pfad!;
        var inhalt = File.ReadAllBytes(eins);

        var zwei = Erfolgreich().Pfad!;

        Assert.Equal(["wra-20260615-120000-anlagen-0.wrsicherung", "wra-20260615-120001-anlagen-0.wrsicherung"], Dateien());
        Assert.NotEqual(eins, zwei);
        Assert.Equal(inhalt, File.ReadAllBytes(eins));
    }

    // Vorhandene Sicherungen, je einen Tag auseinander. Ihr Inhalt spielt beim Aufräumen keine Rolle.
    private List<string> AlteSicherungen(int anzahl, string anlagen = "-anlagen-1")
    {
        var namen = Enumerable.Range(0, anzahl)
            .Select(i => $"wra-{new DateTime(2026, 1, 1).AddDays(i):yyyyMMdd}-080000{anlagen}.wrsicherung").ToList();
        foreach (var name in namen)
            File.WriteAllText(Path.Combine(_ziel, name), "alt");
        return namen;
    }

    [Fact]
    public void Es_bleiben_30_und_die_neuste_je_Monat()
    {
        Anlage();
        string[] fremde =
        [
            "notizen.txt", "wra-20200101-000000.wrsicherung.bak", "wra-20200101-000000 - Kopie.wrsicherung",
            "alt-wra-20200101-000000.wrsicherung", "wra-20209999-000000.wrsicherung",
            "wra-20200101-000000-anlagen-x.wrsicherung",
        ];
        foreach (var name in fremde)
            File.WriteAllText(Path.Combine(_ziel, name), "fremd");
        var erstellt = new List<string>();

        for (var i = 0; i < 50; i++)
        {
            erstellt.Add(Path.GetFileName(Erfolgreich().Pfad!));
            _uhr.Jetzt = _uhr.Jetzt.AddDays(1);
        }

        // Vom 15. Juni an 50 Tage: Der Juni wäre ganz weg, seine letzte bleibt.
        Assert.StartsWith("wra-20260630", erstellt[15], StringComparison.Ordinal);
        Assert.Equal(erstellt.Skip(20).Append(erstellt[15]).Concat(fremde).Order(), Dateien());
    }

    [Theory]
    [InlineData(0, "-anlagen-0")] // Eine leere App räumt nie auf.
    [InlineData(1, "-anlagen-2")] // Ein zweiter Laptop mit weniger Anlagen.
    [InlineData(1, "")]           // Wie viel darin steckt, ist nicht bekannt.
    public void Wenig_verdraengt_volle_Sicherungen_nicht(int anlagen, string alt)
    {
        var alte = AlteSicherungen(35, alt);
        for (var i = 0; i < anlagen; i++)
            Anlage();

        // Auch am zweiten Tag: Dann ist die neuste schon eine mit wenig darin.
        var neue = new[] { Path.GetFileName(Erfolgreich().Pfad!), Path.GetFileName(Erfolgreich().Pfad!) };

        Assert.Equal(alte.Concat(neue).Order(), Dateien());
    }

    [Fact]
    public void Aufgeraeumt_wird_nur_was_nicht_mehr_enthaelt()
    {
        Anlage();
        var volle = AlteSicherungen(3, "-anlagen-5");
        var gleiche = Enumerable.Range(1, 30).Select(i => $"wra-202603{i:00}-080000-anlagen-1.wrsicherung").ToList();
        foreach (var name in gleiche)
            File.WriteAllText(Path.Combine(_ziel, name), "alt");

        var neu = Path.GetFileName(Erfolgreich().Pfad!);

        Assert.Equal(volle.Concat(gleiche.Skip(1)).Append(neu).Order(), Dateien());
    }

    [Fact]
    public void Die_neue_Sicherung_bleibt_auch_bei_verstellter_Uhr()
    {
        Anlage();
        var alte = AlteSicherungen(30);
        _uhr.Jetzt = new(2001, 1, 1, 0, 0, 0, TimeSpan.Zero);

        var neu = Path.GetFileName(Erfolgreich().Pfad!);

        Assert.Equal(alte.Skip(1).Append(neu).Order(), Dateien());
    }

    [Theory]
    [InlineData(0)]   // Kennung
    [InlineData(5)]   // Salt
    [InlineData(25)]  // Nonce
    [InlineData(100)] // verschlüsselte Daten
    [InlineData(-1)]  // Prüfwert am Ende
    public void Fehler_loescht_nichts(int stelle)
    {
        var alte = AlteSicherungen(30);
        _sicherung.VorDerPruefung = pfad =>
        {
            var daten = File.ReadAllBytes(pfad);
            daten[stelle < 0 ? daten.Length + stelle : stelle] ^= 1;
            File.WriteAllBytes(pfad, daten);
        };

        var ergebnis = _sicherung.Erstelle(_ziel, Passwort);

        Assert.False(ergebnis.Erfolg);
        Assert.Contains(_ziel, ergebnis.Fehler);
        Assert.DoesNotContain(Passwort, ergebnis.Fehler);
        Assert.Equal(alte, Dateien());
        Assert.Null(_einstellungen.Lies(Sicherung.SchluesselLetzteSicherung));
    }

    [Fact]
    public void Abgeschnittene_Datei_faellt_bei_der_Pruefung_auf()
    {
        _sicherung.VorDerPruefung = pfad =>
        {
            using var strom = new FileStream(pfad, FileMode.Open);
            strom.SetLength(20);
        };

        Assert.False(_sicherung.Erstelle(_ziel, Passwort).Erfolg);
        Assert.Empty(Dateien());
    }

    [Theory]
    [InlineData("2026-06-14T12:00:00+02:00", true)]   // gestern
    [InlineData("2026-06-15T00:30:00+02:00", false)]  // heute
    [InlineData("2026-06-14T22:30:00+00:00", false)]  // nach UTC gestern, lokal heute
    [InlineData("2026-06-14T21:30:00+00:00", true)]   // lokal gestern, 23:30
    [InlineData("2027-01-01T12:00:00+02:00", true)]   // Uhr war verstellt: lieber einmal zu viel
    [InlineData(null, true)]                          // noch nie
    public void Faellig(string? letzte, bool erwartet) =>
        Assert.Equal(erwartet, _sicherung.IstFaellig(letzte is null
            ? null
            : DateTimeOffset.Parse(letzte, System.Globalization.CultureInfo.InvariantCulture)));

    [Theory]
    [InlineData("")]
    [InlineData("          ")]
    public void Leeres_Passwort(string passwort) =>
        Assert.Throws<ArgumentException>(() => _sicherung.Erstelle(_ziel, passwort));

    [Theory]
    [InlineData("123456789")]
    [InlineData("u\u0308u\u0308u\u0308u\u0308u\u0308")] // zehn Zeichen zerlegt, fünf zusammengesetzt
    public void Kurzes_Passwort(string passwort)
    {
        var fehler = Assert.Throws<ArgumentException>(() => _sicherung.Erstelle(_ziel, passwort));

        Assert.DoesNotContain(passwort, fehler.Message);
        Assert.Empty(Dateien());
    }

    [Fact]
    public void Zehn_Zeichen_genuegen() => Assert.True(_sicherung.Erstelle(_ziel, "1234567890").Erfolg);

    [Fact]
    public void Passwort_bleibt_im_Schluesselbund()
    {
        if (!OperatingSystem.IsMacOS())
        {
            Assert.Skip("Den Schlüsselbund gibt es nur auf dem Mac.");
            return;
        }

        var bund = new Schluesselbund(_db);
        var cloud = new Schluesselbund(_db, "Cloud");
        try
        {
            Assert.Null(bund.Lies());
            cloud.Merke("Anmeldung");

            bund.Merke("ein anderes, älteres");
            bund.Merke(Passwort);

            Assert.Equal(Passwort, new Schluesselbund(_db).Lies());
            Assert.Equal("Anmeldung", cloud.Lies());
            Assert.Equal("Anmeldung", new Schluesselbund(_db, "Cloud").Lies());
        }
        finally
        {
            bund.Entferne();
            cloud.Entferne();
        }

        Assert.Null(bund.Lies());
        Assert.Null(cloud.Lies());
    }

    [Fact]
    public void Passwort_bleibt_im_Tresor()
    {
        if (!OperatingSystem.IsWindows())
        {
            Assert.Skip("DPAPI gibt es nur unter Windows.");
            return;
        }

        var tresor = new PasswortTresor(_db);
        Assert.Null(tresor.Lies());

        tresor.Merke(Passwort);
        tresor.Merke(Passwort);

        Assert.Equal(Passwort, new PasswortTresor(_db).Lies());
        var datei = File.ReadAllBytes(_ordner.Datei("sicherung.tresor"));
        Assert.Equal(-1, datei.AsSpan().IndexOf("nur-zum-Testen"u8));

        // Die Anmeldung bei der Cloud liegt daneben und kommt der Sicherung nicht in die Quere.
        var cloud = new PasswortTresor(_db, "Cloud");
        Assert.Null(cloud.Lies());
        cloud.Merke("anderes");
        Assert.Equal((Passwort, "anderes"), (tresor.Lies(), cloud.Lies()));

        // Ebenso das Gerätepasswort. Leer heisst vergessen.
        var geraet = new PasswortTresor(_db, "Geraet");
        geraet.Merke("drittes");
        Assert.Equal((Passwort, "anderes", "drittes"), (tresor.Lies(), cloud.Lies(), geraet.Lies()));
        Assert.Equal(-1, File.ReadAllBytes(_ordner.Datei("geraet.tresor")).AsSpan().IndexOf("drittes"u8));
        geraet.Merke("");
        Assert.Equal("", geraet.Lies());

        File.WriteAllBytes(_ordner.Datei("sicherung.tresor"), [1, 2, 3]);
        Assert.Null(tresor.Lies());
    }
}
