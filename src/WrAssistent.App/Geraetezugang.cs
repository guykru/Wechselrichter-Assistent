using WrAssistent.Deye;
using WrAssistent.DeyeLesen;
using WrAssistent.Verbindung;

namespace WrAssistent.App;

/// <summary>Eine offene Sitzung, eine Hilfe oder beides: ein Gerät, das antwortet, aber unbekannt ist.</summary>
public sealed record Verbindungsversuch(Sitzung? Sitzung, Hilfe? Hilfe);

/// <summary>
/// Der Weg der Oberfläche zum Gerät: suchen und verbinden. Lesen kann danach nur die Sitzung, schreiben niemand.
/// </summary>
public sealed class Geraetezugang(Func<IReadOnlyList<Netz>>? netze = null, Suchports? ports = null,
    TimeSpan? frist = null)
{
    private readonly LoggerSuche _suche = new(ports);
    private readonly Ausleser _ausleser = new(Registerkarte.Eingebettet, Regelleser.LadeEingebettet().Modelle);
    private readonly Dictionary<Guid, Verbindungsangaben> _angaben = [];

    /// <summary>Was zuletzt für diese Anlage eingegeben oder gefunden wurde.</summary>
    public Verbindungsangaben? Bekannt(Guid anlageId) => _angaben.GetValueOrDefault(anlageId);

    public void Merke(Guid anlageId, Verbindungsangaben angaben) => _angaben[anlageId] = angaben;

    public Task<IReadOnlyList<Fund>> SucheAsync(CancellationToken ct) =>
        Task.Run(() => _suche.SucheAsync((netze ?? Netze.Eigene)(), ct), ct);

    /// <param name="fund">Ein frischer Fund der Suche. Ohne ihn wird die Adresse zuerst geprüft.</param>
    public Task<Verbindungsversuch> VerbindeAsync(Fund? fund, Verbindungsangaben angaben, CancellationToken ct) =>
        Task.Run(async () =>
        {
            if (angaben.Ip is { } ip && !ip.Equals(fund?.Ip))
            {
                fund = await _suche.PruefeAsync(ip, ct);
            }

            if (angaben.Ergaenze(fund) is not { } ziel || (fund is null && angaben.Art == Verbindungsart.Automatisch))
            {
                return new Verbindungsversuch(null, Verbindungshilfe.Rate(fund, angaben));
            }

            try
            {
                var sitzung = await Sitzung.OeffneAsync(ziel, angaben, _ausleser, ct, ports, frist);
                return new Verbindungsversuch(sitzung, sitzung.Geraet.ModellId is null
                    ? Verbindungshilfe.Rate(fund, angaben, geraet: sitzung.Geraet)
                    : null);
            }
            catch (VerbindungsFehler e)
            {
                return new Verbindungsversuch(null, Verbindungshilfe.Rate(fund, angaben, e));
            }
        }, ct);
}
