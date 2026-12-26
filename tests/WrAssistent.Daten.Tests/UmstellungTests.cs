using WrAssistent.Kern;

namespace WrAssistent.Daten.Tests;

// Der Wechsel vom ausgelieferten Stand 4 auf den Stand mit Kunden.
public sealed class UmstellungTests : IDisposable
{
    private readonly Testordner _ordner = new();
    private readonly Guid _id = Guid.NewGuid();

    public void Dispose() => _ordner.Dispose();

    private string Kopienordner => _ordner.Datei(Altkopien.UmstellungName);

    private string[] Kopien => Directory.Exists(Kopienordner)
        ? [.. Directory.GetFiles(Kopienordner).Order(StringComparer.Ordinal)] : [];

    // Wie nach Version 1.0.1: eine Anlage mit allem, was dazugehört.
    private string Stand4()
    {
        var pfad = _ordner.Datei();
        Datenbank.Oeffne(pfad, [.. Datenbank.Migrationen.Take(4)]).Dispose();
        var foto = Guid.NewGuid();
        Testordner.Sql(pfad, $"""
            INSERT INTO anlagen VALUES ('{_id}', 'Haus Süd', 'Musterdorf', 'Neu', 'lv-12', 'lv-5', 3, 9000, '0.92', 1, 0,
                'Typ', 'SN-0', '1.0', '2026-01-02T03:04:05.0000000+01:00', 'Bemerkung', 'Akku');
            INSERT INTO schritte VALUES ('{_id}', 'batterie', 'Erledigt');
            INSERT INTO istwerte VALUES ('{_id}', 'spannung', '43.6', '2026-01-02T03:04:05.0000000+01:00', 'Abgetippt');
            INSERT INTO entscheidungen VALUES ('{_id}', 'spannung', 'Abgelehnt', 'Wunsch');
            INSERT INTO fotos VALUES ('{foto}', '{_id}', 'netzcode', '{foto:N}.jpg', 'abc');
            INSERT INTO verbindungen VALUES ('{_id}', '192.0.2.7', 1234567890, 1, 'Solarman', NULL, 'lv-12');
            INSERT INTO vorgaben VALUES ('lv-15', 'lv-5', 4, 'batterie.ladestrom', '180', '2026-01-02T03:04:05.0000000+01:00');
            INSERT INTO einstellungen VALUES ('sicherung.zielordner', 'E:\Backup');
            """);
        return pfad;
    }

    [Fact]
    public void Alles_bleibt_und_die_Anlage_hat_noch_keinen_Kunden()
    {
        using var db = Datenbank.Oeffne(Stand4());

        var anlagen = new AnlagenSpeicher(db);
        Assert.Equal(new Anlage(_id, "Haus Süd", "Musterdorf", Anlagenart.Neu,
                new Eckdaten("lv-12", "lv-5", 3, 9000, 0.92m, true, false), "Typ", "SN-0", "1.0",
                new DateTimeOffset(2026, 1, 2, 3, 4, 5, TimeSpan.FromHours(1)), "Akku"),
            Assert.Single(anlagen.Alle()));
        Assert.Equal("Bemerkung", anlagen.Bemerkung(_id));
        Assert.Equal(Schrittstand.Erledigt, anlagen.Schritte(_id)["batterie"]);
        Assert.Equal("43.6", Assert.Single(anlagen.Istwerte(_id)).Wert);
        Assert.Equal("Wunsch", Assert.Single(anlagen.Entscheidungen(_id)).Begruendung);
        Assert.Equal("192.0.2.7", anlagen.Verbindung(_id)!.IpAdresse);
        var foto = Assert.Single(new FotoSpeicher(db).Fotos(_id));
        Assert.Equal(("netzcode", "abc", null), (foto.SchrittId, foto.Sha256, foto.Zeit));
        Assert.Equal("180", Assert.Single(new VorgabenSpeicher(db).Alle()).Wert);
        Assert.Equal(@"E:\Backup", new Einstellungen(db).Lies("sicherung.zielordner"));
        Assert.Empty(new KundenSpeicher(db).Alle());
        Assert.Empty(new KundenSpeicher(db).Zuordnung());
        Assert.Empty(new VerlaufSpeicher(db).Alle());
    }

    [Fact]
    public void Vorher_entsteht_eine_Kopie_im_alten_Stand()
    {
        Datenbank.Oeffne(Stand4()).Dispose();

        var kopie = Assert.Single(Kopien);
        Assert.Equal(4L, Testordner.Sql(kopie, "PRAGMA user_version"));
        Assert.Equal("Haus Süd", Testordner.Sql(kopie, "SELECT name FROM anlagen"));
        Assert.Equal("ok", Testordner.Sql(kopie, "PRAGMA integrity_check"));
    }

    // Nach einem Absturz stehen die letzten Eingaben nur im WAL.
    [Fact]
    public void Die_Kopie_enthaelt_auch_was_noch_im_WAL_steht()
    {
        var pfad = Stand4();
        string ausfall;
        using (var db = Datenbank.Oeffne(pfad, [.. Datenbank.Migrationen.Take(4)]))
        {
            db.Transaktion(t => t.Fuehre("UPDATE anlagen SET name = 'Erst im WAL'"));
            ausfall = _ordner.Stromausfall(pfad);
        }

        Datenbank.Oeffne(ausfall).Dispose();

        Assert.Equal("Erst im WAL", Testordner.Sql(Assert.Single(Kopien), "SELECT name FROM anlagen"));
    }

    [Fact]
    public void Ohne_Umstellung_keine_Kopie()
    {
        Datenbank.Oeffne(_ordner.Datei()).Dispose();
        Datenbank.Oeffne(_ordner.Datei()).Dispose();

        Assert.Empty(Kopien);
    }

    [Fact]
    public void Es_bleiben_hoechstens_zwei_Kopien()
    {
        Directory.CreateDirectory(Kopienordner);
        foreach (var name in new[] { "stand-2_2026-01-01_120000.db", "stand-3_2026-02-01_120000.db", "fremd.txt" })
            File.WriteAllText(Path.Combine(Kopienordner, name), "alt");

        Datenbank.Oeffne(Stand4()).Dispose();

        Assert.Equal(3, Kopien.Length);
        Assert.DoesNotContain(Kopien, k => k.Contains("stand-2", StringComparison.Ordinal));
        Assert.Contains(Kopien, k => k.EndsWith("fremd.txt", StringComparison.Ordinal));
    }

    [Fact]
    public void Gelingt_die_Kopie_nicht_wird_auch_nicht_umgestellt()
    {
        var pfad = Stand4();
        File.WriteAllText(Kopienordner, "Hier liegt eine Datei statt des Ordners.");

        var fehler = Assert.Throws<IOException>(() => Datenbank.Oeffne(pfad));

        Assert.Contains("Es wurde nichts verändert", fehler.Message);
        Assert.Equal(4L, Testordner.Sql(pfad, "PRAGMA user_version"));
    }

    [Fact]
    public void Altkopien_nennt_und_loescht_beide_Arten()
    {
        Datenbank.Oeffne(Stand4()).Dispose();
        var vorher = Directory.CreateDirectory(Path.Combine(_ordner.Datei(Wiederherstellung.VorherName), "2026-01-02_030405"));
        File.WriteAllText(Path.Combine(vorher.FullName, "daten.db"), "x");
        var fremd = Directory.CreateDirectory(Path.Combine(_ordner.Datei(Wiederherstellung.VorherName), "eigener Ordner"));
        var kopien = new Altkopien(Path.GetDirectoryName(_ordner.Datei())!);

        var alle = kopien.Alle();
        Assert.Equal([Altkopieart.VorUmstellung, Altkopieart.VorWiederherstellung], alle.Select(k => k.Art).Order());
        Assert.Contains(alle, k => k.Zeit == new DateTime(2026, 1, 2, 3, 4, 5));

        kopien.LoescheAlle();

        Assert.Empty(kopien.Alle());
        Assert.True(fremd.Exists);
        Assert.True(File.Exists(_ordner.Datei()));
    }
}
