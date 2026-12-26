using System.Globalization;
using WrAssistent.DeyeLesen;
using WrAssistent.Verbindung;

namespace WrAssistent.DeyeSchreiben;

/// <summary>Hält jede Änderung fest. Kehrt Beginne nicht zurück, geht auch kein Befehl hinaus.</summary>
public interface IAenderungsprotokoll
{
    Guid Beginne(Auslesung stand, Schreibposten posten, Guid? machtRueckgaengig);

    void Beende(Guid id, Schreibergebnis ergebnis);
}

public enum Ausgang { Bestaetigt, NichtUebernommen, Abgelehnt, Ungewiss }

/// <param name="Gelesen">Rohwerte nach dem Schreiben, null wenn sie nicht lesbar waren.</param>
public sealed record Schreibergebnis(Ausgang Ausgang, IReadOnlyList<ushort>? Gelesen, string Hinweis);

/// <summary>Es wurde nichts gesendet, am Gerät ist nichts geändert.</summary>
public sealed class SchreibenAbgebrochen(string meldung, Exception? ursache = null) : Exception(meldung, ursache);

/// <summary>Der Befehl ist hinaus und das Ergebnis bekannt, es liess sich aber nicht speichern.</summary>
public sealed class ErgebnisNichtGespeichert(Schreibergebnis ergebnis, Exception ursache)
    : Exception("Das Ergebnis der Änderung liess sich nicht speichern.", ursache)
{
    public Schreibergebnis Ergebnis { get; } = ergebnis;
}

/// <summary>
/// Führt eine einzelne freigegebene Änderung aus: frisch auslesen, vergleichen, festhalten, einmal senden,
/// zurücklesen, Ergebnis festhalten.
/// </summary>
public sealed class Schreibablauf(Sitzung sitzung, Schreibplan plan, IAenderungsprotokoll protokoll, TimeProvider uhr)
{
    private const int Lesungen = 3;
    private static readonly TimeSpan Pause = TimeSpan.FromSeconds(1);

    /// <param name="ct">Wirkt nur, bis die Änderung festgehalten ist. Danach läuft sie zu Ende.</param>
    /// <param name="machtRueckgaengig">Die Änderung, deren alter Wert zurückkommt. Der Posten stammt dann aus
    /// <see cref="Schreibplan.Rueckweg"/>.</param>
    /// <param name="gezeigt">Was der Installateur bei der Freigabe sah. Der gespeicherte Stand darf nicht lückenhafter sein.</param>
    /// <exception cref="SchreibenAbgebrochen"/>
    /// <exception cref="ErgebnisNichtGespeichert"/>
    public async Task<Schreibergebnis> FuehreAusAsync(Schreibposten posten, Anlagenbezug anlage, CancellationToken ct,
        Guid? machtRueckgaengig = null, Auslesung? gezeigt = null)
    {
        if (posten.Stand != Postenstand.Schreibbar)
        {
            throw new SchreibenAbgebrochen("Diese Einstellung ist nicht zum Schreiben bereit.");
        }

        Auslesung stand;
        try
        {
            stand = await sitzung.LiesAsync(ct);
        }
        catch (VerbindungsFehler e)
        {
            throw new SchreibenAbgebrochen("Das Gerät liess sich vor dem Schreiben nicht auslesen. " + e.Message, e);
        }

        if (gezeigt is not null && gezeigt.Register.Keys.Any(r => !stand.Register.ContainsKey(r)))
        {
            throw new SchreibenAbgebrochen(
                "Das Gerät hat diesmal nicht alle Werte geliefert, der Stand vor der Änderung wäre unvollständig. Bitte neu auslesen.");
        }

        var frisch = machtRueckgaengig is null
            ? plan.Erstelle(stand, anlage, [posten.Ziel])[0]
            : plan.Rueckweg(stand, anlage, posten.Ziel.SollwertId, posten.Nachher);
        if (frisch.Stand == Postenstand.Gesperrt)
        {
            throw new SchreibenAbgebrochen(frisch.Grund);
        }

        if (!frisch.IstGleich(posten))
        {
            throw new SchreibenAbgebrochen("Am Gerät hat sich seit dem Auslesen etwas geändert. Bitte neu auslesen.");
        }

        ct.ThrowIfCancellationRequested();
        var id = protokoll.Beginne(stand, posten, machtRueckgaengig);
        var ergebnis = await SendeAsync(posten);
        try
        {
            protokoll.Beende(id, ergebnis);
        }
        catch (Exception e)
        {
            throw new ErgebnisNichtGespeichert(ergebnis, e);
        }

        return ergebnis;
    }

    // Ab hier steht die Änderung im Buch. Was auch passiert, es braucht ein Ergebnis.
    private async Task<Schreibergebnis> SendeAsync(Schreibposten posten)
    {
        var hinweis = "";
        var abgelehnt = false;
        try
        {
            await new Registerschreiber(sitzung.Leser, Schreibschranke.Erlaubt)
                .SchreibeAsync(posten.Start, posten.Nachher, CancellationToken.None);
        }
        // Nur 1 bis 3 (Befehl, Register oder Wert unzulässig) heissen sicher, dass das Gerät nichts tut. Bei 4 bis 11
        // ist es gestört, arbeitet noch oder ein Zwischengerät hat keine Antwort bekommen.
        catch (GeraeteFehler e)
        {
            abgelehnt = e.Code is >= 1 and <= 3;
            hinweis = abgelehnt ? $"Das Gerät hat den Befehl abgelehnt (Fehler {e.Code})."
                : $"Das Gerät meldet Fehler {e.Code}, der Befehl kann trotzdem noch wirken.";
        }
        catch (SchreibenUngewiss e)
        {
            hinweis = e.Message;
        }
        catch (Exception e)
        {
            return new Schreibergebnis(Ausgang.NichtUebernommen, null,
                "Es wurde nichts gesendet, am Gerät ist nichts geändert. " + e.Message);
        }

        var gelesen = await LiesZurueckAsync(posten, abgelehnt);
        if (gelesen is null)
        {
            return new Schreibergebnis(Ausgang.Ungewiss, null,
                $"{hinweis} Der Wert liess sich nicht zurücklesen.".TrimStart());
        }

        if (gelesen.SequenceEqual(posten.Nachher))
        {
            return new Schreibergebnis(Ausgang.Bestaetigt, gelesen, hinweis);
        }

        return abgelehnt && gelesen.SequenceEqual(posten.Vorher)
            ? new Schreibergebnis(Ausgang.Abgelehnt, gelesen, hinweis)
            : new Schreibergebnis(Ausgang.NichtUebernommen, gelesen, $"{hinweis} Gelesene Rohwerte: "
                .TrimStart() + string.Join(' ', gelesen.Select(g => g.ToString(CultureInfo.InvariantCulture))) + ".");
    }

    // Manche Geräte übernehmen einen Wert erst nach einem Moment. Zählt die letzte gelungene Lesung.
    private async Task<ushort[]?> LiesZurueckAsync(Schreibposten posten, bool abgelehnt)
    {
        ushort[]? gelesen = null;
        for (var i = 0; i < Lesungen; i++)
        {
            if (i > 0)
            {
                await Task.Delay(Pause, uhr);
            }

            try
            {
                gelesen = await sitzung.Leser.LiesAsync(posten.Start, (ushort)posten.Nachher.Count, CancellationToken.None);
            }
            catch (Exception)
            {
                continue;
            }

            if (abgelehnt || gelesen.SequenceEqual(posten.Nachher))
            {
                break;
            }
        }

        return gelesen;
    }
}
