using WrAssistent.Kern;
using WrAssistent.Verbindung;

namespace WrAssistent.DeyeLesen;

public sealed record Auslesung(Geraet Geraet, IReadOnlyDictionary<ushort, ushort> Register,
    IReadOnlyList<Lesewert> Werte, IReadOnlyList<string> Fehler);

public sealed class Ausleser(Registerkarte karte, IReadOnlyList<Modell> modelle)
{
    private static readonly IReadOnlyList<(ushort Start, ushort Anzahl)> Erkennung = [(0, 16), (16, 7)];

    // Schalter-Bits und Netzeinstellungen, deren Bedeutung noch nicht gesichert ist. Sie stehen nur als
    // Rohwerte im Testbericht, damit ein Test am Gerät sie klären kann.
    private static readonly (ushort Start, ushort Anzahl) Klaerung = (178, 16);

    private readonly Istwertleser _istwertleser = new(karte);
    private readonly IReadOnlyList<(ushort Start, ushort Anzahl)> _einstellungen = [.. Bloecke(karte), Klaerung];

    public async Task<Geraet> ErkenneAsync(IRegisterLeser leser, CancellationToken ct,
        string? modellVonHand = null) =>
        Geraeteerkennung.Erkenne(await ErkennungAsync(leser, ct), modelle, modellVonHand);

    // Ein unbekanntes Gerät wird nur erkannt, nicht weiter gelesen. Dann ist Werte leer.
    public async Task<Auslesung> LiesAsync(IRegisterLeser leser, CancellationToken ct, string? modellVonHand = null)
    {
        var register = await ErkennungAsync(leser, ct);
        var geraet = Geraeteerkennung.Erkenne(register, modelle, modellVonHand);
        if (geraet.ModellId is null)
        {
            return new Auslesung(geraet, register, [], []);
        }

        var fehler = new List<string>();
        await LiesBloeckeAsync(leser, _einstellungen, register, fehler, ct);
        return new Auslesung(geraet, register, _istwertleser.Deute(geraet, register), fehler);
    }

    public async Task<Livewerte> LiveAsync(IRegisterLeser leser, Geraet geraet, CancellationToken ct)
    {
        var register = new Dictionary<ushort, ushort>();
        if (!await LiesBloeckeAsync(leser, Live.Bloecke, register, [], ct))
        {
            throw new VerbindungsFehler("Das Gerät antwortet nicht mehr.");
        }

        await LiesLeistungenAsync(leser, register, ct);
        return Live.Deute(geraet, register);
    }

    public async Task<Geraeteinfo> InfoAsync(IRegisterLeser leser, Geraet geraet, CancellationToken ct)
    {
        var register = new Dictionary<ushort, ushort>();
        var fehler = new List<string>();
        if (!await LiesBloeckeAsync(leser, Geraeteinfo.Bloecke, register, fehler, ct))
        {
            throw new VerbindungsFehler("Das Gerät antwortet nicht mehr.");
        }

        return Geraeteinfo.Deute(geraet, register, fehler);
    }

    // Kippt eine Leistung um 0 W zwischen den Anfragen das Vorzeichen, passen tiefes und hohes Wort nicht
    // zusammen und der Wert läge 65 kW daneben. Darum zählt nur, was vorher und nachher gleich war.
    private static async Task LiesLeistungenAsync(IRegisterLeser leser, Dictionary<ushort, ushort> register,
        CancellationToken ct)
    {
        const int Versuche = 3;
        try
        {
            var vorher = await LiesMitWiederholungAsync(leser, Live.HoheWorte, ct);
            for (var versuch = 1; ; versuch++)
            {
                Merke(register, Live.TiefeWorte.Start, await LiesMitWiederholungAsync(leser, Live.TiefeWorte, ct));
                var nachher = await LiesMitWiederholungAsync(leser, Live.HoheWorte, ct);
                if (nachher.SequenceEqual(vorher) || versuch == Versuche)
                {
                    for (var i = 0; i < nachher.Length; i++)
                    {
                        if (nachher[i] == vorher[i])
                        {
                            register[(ushort)(Live.HoheWorte.Start + i)] = nachher[i];
                        }
                    }

                    return;
                }

                vorher = nachher;
            }
        }
        catch (GeraeteFehler)
        {
            // Dieses Gerät kennt die Register nicht, die Leistungen bleiben leer.
        }
    }

    private static async Task<Dictionary<ushort, ushort>> ErkennungAsync(IRegisterLeser leser, CancellationToken ct)
    {
        var register = new Dictionary<ushort, ushort>();
        foreach (var block in Erkennung)
        {
            Merke(register, block.Start, await LiesMitWiederholungAsync(leser, block, ct));
        }

        return register;
    }

    // Ein fehlender Block ist verkraftbar. Fallen zwei nacheinander aus, ist das Gerät wohl weg.
    // Dann wird abgebrochen (false), was schon gelesen ist, bleibt gültig.
    private static async Task<bool> LiesBloeckeAsync(IRegisterLeser leser,
        IReadOnlyList<(ushort Start, ushort Anzahl)> bloecke, Dictionary<ushort, ushort> register,
        List<string> fehler, CancellationToken ct)
    {
        var vorherAusgefallen = false;
        foreach (var block in bloecke)
        {
            try
            {
                Merke(register, block.Start, await LiesMitWiederholungAsync(leser, block, ct));
                vorherAusgefallen = false;
            }
            catch (VerbindungsFehler e)
            {
                fehler.Add($"Register {block.Start} bis {block.Start + block.Anzahl - 1}: {e.Message}");
                if (vorherAusgefallen && e is not GeraeteFehler)
                {
                    fehler.Add("Abgebrochen, das Gerät antwortet nicht mehr.");
                    return false;
                }

                vorherAusgefallen = e is not GeraeteFehler;
            }
        }

        return true;
    }

    // WLAN-Logger verlieren einzelne Antworten.
    private static async Task<ushort[]> LiesMitWiederholungAsync(IRegisterLeser leser,
        (ushort Start, ushort Anzahl) block, CancellationToken ct)
    {
        try
        {
            return await leser.LiesAsync(block.Start, block.Anzahl, ct);
        }
        catch (VerbindungsFehler e) when (e is not GeraeteFehler)
        {
            return await leser.LiesAsync(block.Start, block.Anzahl, ct);
        }
    }

    private static void Merke(Dictionary<ushort, ushort> register, ushort start, ushort[] werte)
    {
        for (var i = 0; i < werte.Length; i++)
        {
            register[(ushort)(start + i)] = werte[i];
        }
    }

    // Fasst die Register der Karte zu möglichst wenigen Anfragen zusammen.
    private static List<(ushort Start, ushort Anzahl)> Bloecke(Registerkarte karte)
    {
        var bloecke = new List<(ushort Start, ushort Anzahl)>();
        foreach (var e in karte.Register.Where(e => e.Start > 22).OrderBy(e => e.Start))
        {
            var ende = e.Start + e.Anzahl;
            if (bloecke.Count > 0 && ende - bloecke[^1].Start <= ModbusRahmen.MaxRegister)
            {
                bloecke[^1] = (bloecke[^1].Start, (ushort)(ende - bloecke[^1].Start));
            }
            else
            {
                bloecke.Add((e.Start, e.Anzahl));
            }
        }

        return bloecke;
    }
}
