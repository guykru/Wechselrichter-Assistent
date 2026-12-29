using WrAssistent.App.AnsichtModelle;
using WrAssistent.App.Demo;
using WrAssistent.Daten;
using WrAssistent.Deye;
using WrAssistent.Kern;

namespace WrAssistent.App;

/// <summary>Öffnet Datenbank und Regeln. Was dabei schiefgeht, wird eine lesbare Seite statt eines Absturzes.</summary>
public static class Anwendungsstart
{
    public static string Standardpfad => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        Anwendung.Name, "daten.db");

    /// <summary>
    /// Liefert ein <see cref="HauptModell"/> oder ein <see cref="StartfehlerModell"/>. Ist der Demo-Modus
    /// eingeschaltet, zeigt das Modell seine Daten, und die echten bleiben zu.
    /// </summary>
    public static object Starte(string pfad, Ansichtsregister register, Func<IHerstellerModul>? modul = null,
        TimeProvider? uhr = null, Func<Datenbank, IPasswortTresor>? tresor = null,
        IFestplattenschutz? schutz = null, Func<Datenbank, IPasswortTresor>? geraetetresor = null)
    {
        try
        {
            var regeln = (modul ?? (() => new DeyeModul()))();
            var ordner = Path.GetDirectoryName(Path.GetFullPath(pfad))!;
            var demo = new Demomodus(ordner);
            demo.Raeume();
            string? demofehler = null;
            if (demo.IstAktiv)
            {
                try
                {
                    // Ein eigener Tresor: Das echte Passwort hat in der Demo nichts verloren.
                    return Oeffne(demo.Pfad, register, regeln, uhr, _ => new Sitzungstresor(), schutz, null, istDemo: true);
                }
                // Eine kaputte Demo darf nie den Weg zu den echten Daten versperren.
                catch (Exception e)
                {
                    demofehler = $"Der Demo-Modus liess sich nicht öffnen und ist beendet. Du siehst deine echten Daten. {e.Message}";
                    demo.VersucheZuBeenden();
                }
            }

            // Hat ein Stromausfall eine Wiederherstellung unterbrochen, muss sie vor dem Öffnen fertig werden.
            Wiederherstellung.SetzeFort(ordner);
            var haupt = Oeffne(pfad, register, regeln, uhr, tresor, schutz, geraetetresor, istDemo: false);
            haupt.Meldung ??= demofehler;
            return haupt;
        }
        // Hier zählt jede Ausnahme: Ohne diese Seite sähe der Installateur nur, dass nichts startet.
        catch (Exception e)
        {
            return StartfehlerModell.Aus(e, pfad, uhr);
        }
    }

    private static HauptModell Oeffne(string pfad, Ansichtsregister register, IHerstellerModul regeln, TimeProvider? uhr,
        Func<Datenbank, IPasswortTresor>? tresor, IFestplattenschutz? schutz, Func<Datenbank, IPasswortTresor>? geraetetresor,
        bool istDemo)
    {
        var db = Datenbank.Oeffne(pfad);
        try
        {
            // Ein fremder Tresor heisst Demo oder Test. Dort bleiben auch die Anmeldung bei der Cloud und das
            // Gerätepasswort im Speicher.
            var cloudtresor = tresor is null ? null : new Sitzungstresor();
            var geraet = geraetetresor?.Invoke(db) ?? (tresor is null ? null : new Sitzungstresor());
            return new HauptModell(new Dienste(db, regeln, uhr, tresor?.Invoke(db), schutz, cloudtresor, geraet)
            {
                IstDemo = istDemo,
            }, register);
        }
        catch
        {
            db.Dispose();
            throw;
        }
    }
}
