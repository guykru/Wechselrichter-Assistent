using WrAssistent.App.AnsichtModelle;
using WrAssistent.Daten;
using WrAssistent.Deye;
using WrAssistent.Kern;

namespace WrAssistent.App;

/// <summary>Öffnet Datenbank und Regeln. Was dabei schiefgeht, wird eine lesbare Seite statt eines Absturzes.</summary>
public static class Anwendungsstart
{
    public static string Standardpfad => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "Wechselrichter-Assistent", "daten.db");

    /// <summary>Liefert ein <see cref="HauptModell"/> oder ein <see cref="StartfehlerModell"/>.</summary>
    public static object Starte(string pfad, Ansichtsregister register, Func<IHerstellerModul>? modul = null)
    {
        Dienste? dienste = null;
        try
        {
            var regeln = (modul ?? (() => new DeyeModul()))();
            dienste = new Dienste(Datenbank.Oeffne(pfad), regeln);
            return new HauptModell(dienste, register);
        }
        // Hier zählt jede Ausnahme: Ohne diese Seite sähe der Installateur nur, dass nichts startet.
        catch (Exception e)
        {
            dienste?.Dispose();
            return StartfehlerModell.Aus(e, pfad);
        }
    }
}
