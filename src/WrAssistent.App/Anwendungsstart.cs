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
    public static object Starte(string pfad, Ansichtsregister register, Func<IHerstellerModul>? modul = null,
        TimeProvider? uhr = null, Func<Datenbank, IPasswortTresor>? tresor = null,
        IFestplattenschutz? schutz = null)
    {
        Dienste? dienste = null;
        try
        {
            var regeln = (modul ?? (() => new DeyeModul()))();
            // Hat ein Stromausfall eine Wiederherstellung unterbrochen, muss sie vor dem Öffnen fertig werden.
            Wiederherstellung.SetzeFort(Path.GetDirectoryName(Path.GetFullPath(pfad))!);
            var db = Datenbank.Oeffne(pfad);
            dienste = new Dienste(db, regeln, uhr, tresor?.Invoke(db), schutz);
            return new HauptModell(dienste, register);
        }
        // Hier zählt jede Ausnahme: Ohne diese Seite sähe der Installateur nur, dass nichts startet.
        catch (Exception e)
        {
            dienste?.Dispose();
            return StartfehlerModell.Aus(e, pfad, uhr);
        }
    }
}
