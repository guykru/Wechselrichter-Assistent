using System.Collections.ObjectModel;

namespace WrAssistent.App.AnsichtModelle;

public static class Abgleich
{
    /// <summary>
    /// Bringt die Liste auf den neuen Stand und fasst nur an, was anders ist. Eine ganz neue Liste nähme dem
    /// Feld den Fokus, in das man gerade wechselt, und dem Knopf den Klick.
    /// </summary>
    public static void Uebernimm<T>(this ObservableCollection<T> liste, IReadOnlyList<T> neu)
        where T : class
    {
        for (var i = liste.Count - 1; i >= 0; i--)
        {
            if (!neu.Contains(liste[i]))
            {
                liste.RemoveAt(i);
            }
        }

        for (var i = 0; i < neu.Count; i++)
        {
            var alt = liste.IndexOf(neu[i]);
            if (alt < 0)
            {
                liste.Insert(i, neu[i]);
            }
            else if (alt != i)
            {
                liste.Move(alt, i);
            }
        }
    }
}
