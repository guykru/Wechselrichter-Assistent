namespace WrAssistent.App.AnsichtModelle;

/// <summary>Was unter Windows und auf dem Mac anders heisst.</summary>
public sealed record Systemtexte
{
    public static Systemtexte Windows { get; } = new()
    {
        Einstellungsseite = new("ms-settings:deviceencryption"),
        EinstellungenOeffnen = "Windows-Einstellungen öffnen",
        EinstellungenVonHand = "Die Einstellungen lassen sich hier nicht öffnen. Öffne sie über das Startmenü und "
            + "suche nach «Geräteverschlüsselung».",
        Verschluesselt = "Geht der Laptop verloren, kann ohne deine Windows-Anmeldung oder den "
            + "Wiederherstellungsschlüssel niemand die Daten lesen.",
        SchaltEin = "Schalte in Windows die Geräteverschlüsselung ein und bewahre den Wiederherstellungsschlüssel auf.",
        VerschluesseltGerade = "Windows verschlüsselt die Festplatte gerade",
        KeineAuskunft = "Windows gibt der App dazu keine Auskunft. Sieh in den Windows-Einstellungen unter "
            + "«Geräteverschlüsselung» oder «BitLocker» nach, ob der Schutz eingeschaltet ist.",
        KeinNetz = "Windows erlaubt gerade keinen Zugriff auf das Netz.",
    };

    public static Systemtexte Mac { get; } = new()
    {
        Einstellungsseite = new("x-apple.systempreferences:com.apple.settings.PrivacySecurity.extension?FileVault"),
        EinstellungenOeffnen = "Systemeinstellungen öffnen",
        EinstellungenVonHand = "Die Einstellungen lassen sich hier nicht öffnen. Öffne sie über das Apple-Menü und "
            + "suche nach «FileVault».",
        Verschluesselt = "Geht der Laptop verloren, kann ohne dein Mac-Passwort oder den "
            + "Wiederherstellungsschlüssel niemand die Daten lesen.",
        SchaltEin = "Schalte in den Systemeinstellungen FileVault ein und bewahre den Wiederherstellungsschlüssel auf.",
        VerschluesseltGerade = "Der Mac verschlüsselt die Festplatte gerade",
        KeineAuskunft = "Der Mac gibt der App dazu keine Auskunft. Sieh in den Systemeinstellungen unter "
            + "«Datenschutz & Sicherheit» nach, ob FileVault eingeschaltet ist.",
        KeinNetz = "macOS erlaubt gerade keinen Zugriff auf das Netz.",
    };

    public static Systemtexte Hier { get; } = OperatingSystem.IsMacOS() ? Mac : Windows;

    /// <summary>Führt direkt zur Verschlüsselung. Kennt das System die Seite nicht, öffnet es die Einstellungen.</summary>
    public required Uri Einstellungsseite { get; init; }

    public required string EinstellungenOeffnen { get; init; }

    public required string EinstellungenVonHand { get; init; }

    public required string Verschluesselt { get; init; }

    public required string SchaltEin { get; init; }

    public required string VerschluesseltGerade { get; init; }

    public required string KeineAuskunft { get; init; }

    public required string KeinNetz { get; init; }
}
