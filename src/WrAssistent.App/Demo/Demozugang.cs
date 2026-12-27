using System.Net;
using WrAssistent.App.AnsichtModelle;
using WrAssistent.DeyeLesen;
using WrAssistent.Verbindung;

namespace WrAssistent.App.Demo;

/// <summary>Der Weg zum simulierten Gerät einer Anlage. Hier geht nichts ins Netz, auch nicht beim Suchen.</summary>
internal sealed class Demozugang(Dienste dienste, AnlageModell anlage) : Geraetezugang
{
    /// <summary>Was die Suche findet. Adresse und Nummer sind erfunden.</summary>
    public static readonly Fund Fund = new(IPAddress.Parse("192.168.0.50"), 1000000001, Port8899: false, Port502: true);

    public override Task<IReadOnlyList<Fund>> SucheAsync(CancellationToken ct) =>
        Task.FromResult<IReadOnlyList<Fund>>([Fund]);

    public override async Task<Verbindungsversuch> VerbindeAsync(Fund? fund, Verbindungsangaben angaben, CancellationToken ct)
    {
        var geraet = new Demogeraet(dienste.Modul, anlage.Eckdaten, anlage.Art, anlage.Seriennummer, dienste.Uhr);
        var ausleser = new Ausleser(Registerkarte.Eingebettet, dienste.Modul.Modelle);
        return new Verbindungsversuch(await Sitzung.SimuliereAsync(geraet, ausleser, ct), null);
    }
}
