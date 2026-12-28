using WrAssistent.Deye;
using WrAssistent.DeyeLesen;
using WrAssistent.DeyeLesen.Tests;
using WrAssistent.Kern;

namespace WrAssistent.DeyeSchreiben.Tests;

// Das Gerät aus Beispiel.Lv15 mit einer passenden Anlage: 4 Module zu 5.1 kWh, Typ mit belegtem Strom.
internal static class Fall
{
    public const string Seriennummer = "TEST000001";

    public static readonly IReadOnlyList<Modell> Modelle = Regelleser.LadeEingebettet().Modelle;
    public static readonly IReadOnlyList<Batterietyp> Batterien = Regelleser.LadeEingebettet().Batterien;

    public static readonly Anlagenbezug Anlage = new("lv-15", Seriennummer, "lv-5", "SE-G5.1 Pro-B", 4);

    // Die ausgelieferte Karte gibt die Ströme nicht frei. Ihre Regeln gelten trotzdem und bleiben geprüft.
    public static readonly Schreibkarte MitStroemen = Schreibkarte.Eingebettet with
    {
        Freigaben = [new("lv-15", null, Freigabestand.ImTest, [.. Schreibkarte.Eingebettet.Register.Select(e => e.Id)], "Test")],
    };

    public static Schreibplan Plan(Schreibkarte? karte = null, bool testversion = true) =>
        new(karte ?? MitStroemen, Modelle, Batterien, testversion);

    public static Auslesung Auslesung(IReadOnlyDictionary<ushort, ushort> register, string? modellVonHand = null)
    {
        var geraet = Geraeteerkennung.Erkenne(register, Modelle, modellVonHand);
        return new Auslesung(geraet, register, new Istwertleser(Registerkarte.Eingebettet).Deute(geraet, register), []);
    }

    public static Dictionary<ushort, ushort> Geraet(params (int Register, int Wert)[] anders)
    {
        var register = Beispiel.Lv15();
        foreach (var (r, w) in anders)
        {
            register[(ushort)r] = (ushort)w;
        }

        return register;
    }

    public static Zielwert Ziel(string id, string wert) =>
        new(id, wert, RegelStatus.Bestaetigt, new Quelle("Test", ""));
}
