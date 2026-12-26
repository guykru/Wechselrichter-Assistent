#:property PublishAot=false
#:project ../src/WrAssistent.App/WrAssistent.App.csproj

// Hilfsprogramm für den Updatetest im GitHub-Lauf, wird nicht ausgeliefert. Es arbeitet mit den echten Daten
// des angemeldeten Benutzers und läuft deshalb nur auf einem Testrechner.
//
// Aufruf: dotnet run installer/Updateprobe.cs -- anlegen | pruefen

using WrAssistent.App;
using WrAssistent.Daten;
using WrAssistent.Kern;

if (Environment.GetEnvironmentVariable("GITHUB_ACTIONS") != "true")
{
    Console.Error.WriteLine("Nur im GitHub-Lauf: Das Programm schreibt in die Daten des Benutzers.");
    return 2;
}

var pfad = Anwendungsstart.Standardpfad;
if (!File.Exists(pfad))
{
    Console.Error.WriteLine($"Es gibt keine Datenbank: {pfad}");
    return 1;
}

// Erfundene Angaben, immer dieselben: So lässt sich nach dem Update jedes Feld vergleichen.
var probe = new Anlage(new Guid("5b0d6c1e-0f3a-4d57-9d0e-2f6a1c7b8e90"), "Haus Beispiel", "Musterdorf", Anlagenart.Neu,
    new Eckdaten("lv-12", "lv-5", 4, 9600, 0.92m, false, false), "", "", "",
    new DateTimeOffset(2026, 6, 15, 12, 0, 0, TimeSpan.FromHours(2)));

using var db = Datenbank.Oeffne(pfad);
var anlagen = new AnlagenSpeicher(db);
switch (args)
{
    case ["anlegen"]:
        anlagen.Speichere(probe);
        anlagen.SetzeBemerkung(probe.Id, "Vor dem Update erfasst");
        Console.WriteLine($"Anlage angelegt in {pfad}");
        return 0;

    case ["pruefen"]:
        var da = anlagen.Alle();
        if (da.Count == 1 && da[0] == probe && anlagen.Bemerkung(probe.Id) == "Vor dem Update erfasst")
        {
            Console.WriteLine($"Die Anlage ist unverändert da: {pfad}");
            return 0;
        }

        Console.Error.WriteLine($"Die Anlage fehlt oder ist verändert, gefunden: {da.Count}");
        return 1;

    default:
        Console.Error.WriteLine("Aufruf: anlegen | pruefen");
        return 2;
}
