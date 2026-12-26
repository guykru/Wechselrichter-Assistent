using WrAssistent.Daten;
using WrAssistent.DeyeLesen;
using WrAssistent.DeyeSchreiben;

namespace WrAssistent.App.Schreiben;

/// <summary>Verbindet den Schreibablauf mit dem Änderungsbuch einer Anlage.</summary>
internal sealed class Aenderungsablage(Dienste dienste, Guid anlageId, string bezeichnung, Schreibeintrag eintrag,
    Action<Guid> begonnen)
    : IAenderungsprotokoll
{
    public Guid Beginne(Auslesung stand, Schreibposten posten, Guid? machtRueckgaengig)
    {
        var jetzt = dienste.Jetzt;
        var geraet = new Geraetestand(Guid.NewGuid(), anlageId, jetzt, stand.Geraet.ModellId!, stand.Geraet.Seriennummer,
            stand.Geraet.Firmware, stand.Register);
        var aenderung = new Aenderung(Guid.NewGuid(), anlageId, geraet.Id, posten.Ziel.SollwertId, bezeichnung,
            posten.Ziel.Status, posten.Start, posten.Vorher, posten.Nachher, null, eintrag.Text(posten.Vorher),
            eintrag.Text(posten.Nachher), "", Schreibstand.Begonnen, "", jetzt, null, machtRueckgaengig);
        dienste.Aenderungen.Beginne(geraet, aenderung);
        begonnen(aenderung.Id);
        return aenderung.Id;
    }

    public void Beende(Guid id, Schreibergebnis ergebnis) => dienste.Aenderungen.Beende(id, ergebnis.Ausgang switch
    {
        Ausgang.Bestaetigt => Schreibstand.Bestaetigt,
        Ausgang.NichtUebernommen => Schreibstand.NichtUebernommen,
        Ausgang.Abgelehnt => Schreibstand.Abgelehnt,
        _ => Schreibstand.Ungewiss,
    }, ergebnis.Gelesen, ergebnis.Gelesen is { } g ? eintrag.Text(g) : "", ergebnis.Hinweis, dienste.Jetzt);
}
