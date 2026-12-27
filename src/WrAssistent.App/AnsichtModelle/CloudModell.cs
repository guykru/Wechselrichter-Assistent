using WrAssistent.Cloud;

namespace WrAssistent.App.AnsichtModelle;

/// <summary>
/// Der Bereich «Cloud»: Anlagen aus Deye Cloud und Solarman ansehen und übernehmen. Ins Internet geht er nur auf
/// Knopfdruck, und er ändert dort nichts. Siehe docs/plan-cloud.md.
/// </summary>
public sealed class CloudModell(HauptModell haupt, IReadOnlyList<ICloudzugang> zugaenge) : IDisposable
{
    public IReadOnlyList<Cloudkonto> Konten { get; } = [.. zugaenge.Select(z => new Cloudkonto(haupt, z))];

    public void Dispose()
    {
        foreach (var konto in Konten)
        {
            konto.Dispose();
        }
    }
}
