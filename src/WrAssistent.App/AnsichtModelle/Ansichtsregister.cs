using Avalonia.Controls;
using Avalonia.Controls.Templates;

namespace WrAssistent.App.AnsichtModelle;

public static class BereichId
{
    public const string Anlagen = "anlagen";
    public const string Cloud = "cloud";
    public const string Backup = "backup";
    public const string Datenschutz = "datenschutz";
    public const string Update = "update";
    public const string Einstellungen = "einstellungen";
}

/// <summary>Ids, die der Rahmen kennt: Dorthin führen Knöpfe, sobald der Reiter angemeldet ist.</summary>
public static class ReiterId
{
    public const string Anlage = "anlage";
    public const string Einrichtung = "einrichtung";
    public const string Protokoll = "protokoll";
    public const string Pruefung = "pruefung";
    public const string Auslesen = "auslesen";
    public const string Geraeteinfo = "geraeteinfo";
    public const string Kontrolle = "kontrolle";
    public const string Live = "live";
}

/// <summary>Ein Eintrag in der Kopfzeile.</summary>
/// <param name="ImDemo">Falsch: Betrifft die echten Daten und ist im Demo-Modus gesperrt.</param>
public sealed record Bereich(string Id, string Name, int Reihenfolge, Func<HauptModell, object> Modell,
    bool ImDemo);

/// <summary>Eine Ansicht zu einer Anlage. <paramref name="Sichtbar"/> entscheidet, für welche.</summary>
/// <param name="ImDemo">Falsch: Fehlt im Demo-Modus.</param>
public sealed record Reiter(string Id, string Name, int Reihenfolge,
    Func<HauptModell, AnlageModell, object> Modell, Func<AnlageModell, bool> Sichtbar,
    bool ImDemo);

/// <summary>
/// Ein Ansichtsmodell mit Eingaben, die noch nicht gespeichert sind. Vor dem Verlassen fragt der
/// Rahmen nach und zeigt den Text.
/// </summary>
public interface IUngespeichert
{
    /// <summary>Null, wenn alles gespeichert ist, sonst was fehlt, als ganzer Satz.</summary>
    string? Ungespeichert { get; }
}

/// <summary>
/// Ein Ansichtsmodell mit Textfeldern. Beim Tippen prüft es nur, gespeichert wird erst hier: Der Rahmen ruft
/// das auf, wenn ein Textfeld den Fokus verliert, bei Enter und vor jedem Verlassen und Schliessen. Sonst
/// bliebe von «108» die «10» stehen.
/// </summary>
public interface IMitEingaben
{
    void UebernimmEingaben();
}

/// <summary>Bereiche und Reiter der App, je mit Name, Modell und Ansicht.</summary>
public sealed class Ansichtsregister
{
    private readonly List<Bereich> _bereiche = [];
    private readonly List<Reiter> _reiter = [];
    private readonly Dictionary<Type, IDataTemplate> _vorlagen = [];

    public IReadOnlyList<Bereich> BereicheSortiert => [.. _bereiche.OrderBy(b => b.Reihenfolge)];

    public IReadOnlyList<Reiter> ReiterSortiert => [.. _reiter.OrderBy(r => r.Reihenfolge)];

    public IReadOnlyCollection<IDataTemplate> Vorlagen => _vorlagen.Values;

    public Ansichtsregister Bereich<TModell, TAnsicht>(string id, string name, int reihenfolge,
        Func<HauptModell, TModell> modell, bool imDemo = true)
        where TModell : class
        where TAnsicht : Control, new()
    {
        if (_bereiche.Any(b => b.Id == id))
        {
            throw new ArgumentException($"Der Bereich «{id}» ist schon angemeldet.", nameof(id));
        }

        _bereiche.Add(new Bereich(id, name, reihenfolge, modell, imDemo));
        Vorlage<TModell, TAnsicht>();
        return this;
    }

    public Ansichtsregister Reiter<TModell, TAnsicht>(string id, string name, int reihenfolge,
        Func<HauptModell, AnlageModell, TModell> modell, Func<AnlageModell, bool>? sichtbar = null,
        bool imDemo = true)
        where TModell : class
        where TAnsicht : Control, new()
    {
        if (_reiter.Any(r => r.Id == id))
        {
            throw new ArgumentException($"Der Reiter «{id}» ist schon angemeldet.", nameof(id));
        }

        _reiter.Add(new Reiter(id, name, reihenfolge, modell, sichtbar ?? (_ => true), imDemo));
        Vorlage<TModell, TAnsicht>();
        return this;
    }

    /// <summary>Eine Seite ohne eigenen Knopf in der Navigation. Der Rahmen öffnet sie selbst.</summary>
    public Ansichtsregister Seite<TModell, TAnsicht>()
        where TModell : class
        where TAnsicht : Control, new()
    {
        Vorlage<TModell, TAnsicht>();
        return this;
    }

    private void Vorlage<TModell, TAnsicht>()
        where TModell : class
        where TAnsicht : Control, new() =>
        _vorlagen[typeof(TModell)] = new FuncDataTemplate(d => d is TModell, (_, _) => new TAnsicht());
}
