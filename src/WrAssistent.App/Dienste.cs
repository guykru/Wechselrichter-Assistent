using WrAssistent.Daten;
using WrAssistent.Kern;

namespace WrAssistent.App;

/// <summary>Alles, was die Ansichtsmodelle ausserhalb der Oberfläche brauchen.</summary>
public sealed class Dienste(Datenbank db, IHerstellerModul modul, TimeProvider? uhr = null) : IDisposable
{
    public IHerstellerModul Modul { get; } = modul;

    public AnlagenSpeicher Anlagen { get; } = new(db);

    public FotoSpeicher Fotos { get; } = new(db);

    public Einstellungen Einstellungen { get; } = new(db);

    public TimeProvider Uhr { get; } = uhr ?? TimeProvider.System;

    public DateTimeOffset Jetzt => Uhr.GetLocalNow();

    public void Dispose() => db.Dispose();
}
