namespace WrAssistent.App.AnsichtModelle;

/// <summary>Stellt auf der Fehlerseite ein Backup wieder her, wenn sich die Datenbank nicht mehr lesen lässt.</summary>
public sealed class RettungModell(string datenordner, TimeProvider uhr) : Wiederherstellungsablauf
{
    public string Datenordner { get; } = datenordner;

    /// <summary>Beides setzt das Fenster. Übergeben werden Datei, Passwort und Anzahl fehlender Fotos.</summary>
    public IDateidialoge? Dialoge { get; set; }

    public Action<string, string, int>? StelleWiederHer { get; set; }

    internal TimeProvider Zeitgeber => Uhr;

    protected override TimeProvider Uhr { get; } = uhr;

    protected override IDateidialoge? Dateiauswahl => Dialoge;

    protected override string? GemerktesPasswort => null;

    protected override string WasErsetztWird =>
        ". Damit werden die beschädigten Daten ersetzt. Die App legt davon vorher eine Kopie im Datenordner ab.";

    protected override void Ersetze(string datei, string passwort, int fehlendeFotos) =>
        StelleWiederHer?.Invoke(datei, passwort, fehlendeFotos);
}
