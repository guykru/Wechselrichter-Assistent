#:property PublishAot=false

// Schreibt «Lizenzen/Lizenzen-Dritter.txt» in den veröffentlichten Ordner, mit jedem ausgelieferten Paket und
// jeder Schrift samt Lizenztext. Fehlt im Verzeichnis etwas oder stimmt eine Version nicht, bricht der Bau ab:
// Eine neue Version kann eine andere Lizenz haben (PDFsharp 6.5.1 steht unter AGPL).
//
// Aufruf: dotnet run installer/Lizenzen.cs -- <veröffentlichter Ordner>

using System.Text;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;

string[] erlaubt = ["MIT", "Apache-2.0", "BSD-3-Clause", "OFL-1.1"];

var ordner = args[0];
var hier = (string)AppContext.GetData("EntryPointFileDirectoryPath")!;
var wurzel = Path.GetDirectoryName(hier)!;
var paketordner = Environment.GetEnvironmentVariable("NUGET_PACKAGES")
    ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".nuget", "packages");
var verzeichnis = Lies(Path.Combine(hier, "lizenzen", "verzeichnis.json"));

var fehler = new List<string>();
var liste = new StringBuilder();
var texte = new List<string>();

var ausgeliefert = Lies(Path.Combine(ordner, "WrAssistent.App.deps.json"))["libraries"]!.AsObject()
    .Where(b => (string)b.Value!["type"]! != "project")
    .Select(b => b.Key.Split('/'))
    .ToList();

// «nur» nennt Pakete, die bloss für Windows (win) oder den Mac (osx) dabei sind.
var system = ausgeliefert.Any(t => t[0].Contains(".Runtime.osx-", StringComparison.Ordinal)) ? "osx" : "win";
var bekannt = verzeichnis["pakete"]!.AsArray()
    .Where(p => p!["nur"] is not { } nur || (string)nur! == system)
    .ToDictionary(p => (string)p!["name"]!, p => p!);

foreach (var teile in ausgeliefert)
{
    var (name, version) = (teile[0], teile[1]);
    if (!bekannt.Remove(name, out var paket))
    {
        fehler.Add($"{name} {version} wird ausgeliefert, steht aber nicht im Verzeichnis.");
        continue;
    }

    // «*» nur für die .NET-Laufzeit: Ihre Version folgt dem SDK, der Lizenztext kommt aus dem Paket selbst.
    if ((string)paket["version"]! is var geprueft && geprueft != "*" && geprueft != version)
    {
        fehler.Add($"{name}: geprüft ist die Lizenz von {geprueft}, ausgeliefert wird {version}.");
        continue;
    }

    var kurz = name.Replace("runtimepack.", "");
    var quelle = Path.Combine(paketordner, kurz.ToLowerInvariant(), version);
    var nuspec = Directory.Exists(quelle) ? Directory.GetFiles(quelle, "*.nuspec").FirstOrDefault() : null;
    if (nuspec is null)
    {
        fehler.Add($"{name}: Das Paket liegt nicht in {quelle}.");
        continue;
    }

    var laut = Regex.Match(File.ReadAllText(nuspec), "<license type=\"expression\">(.*?)</license>").Groups[1].Value;
    if (laut != "" && laut != (string)paket["lizenz"]!)
    {
        fehler.Add($"{name}: Das Paket nennt die Lizenz {laut}, das Verzeichnis {paket["lizenz"]}.");
    }

    Nimm($"{kurz} {version}", paket, paket["texte"]!.AsArray().Select(t => (string)t!).Select(t =>
        t.StartsWith("paket:", StringComparison.Ordinal)
            ? Path.Combine(quelle, t["paket:".Length..])
            : Path.Combine(hier, "lizenzen", t)));
}

fehler.AddRange(bekannt.Keys.Select(n => $"{n} steht im Verzeichnis, wird aber nicht mehr ausgeliefert."));

var schriften = verzeichnis["schriften"]!.AsArray();
foreach (var schrift in schriften)
{
    Nimm((string)schrift!["name"]!, schrift, [Path.Combine(wurzel, (string)schrift["ordner"]!, (string)schrift["text"]!)]);
}

var gedeckt = schriften.Select(s => Path.GetFullPath(Path.Combine(wurzel, (string)s!["ordner"]!))).ToHashSet();
fehler.AddRange(Directory.EnumerateFiles(Path.Combine(wurzel, "src"), "*.*", SearchOption.AllDirectories)
    .Where(d => Path.GetExtension(d).ToLowerInvariant() is ".ttf" or ".otf" or ".woff" or ".woff2")
    .Where(d => !gedeckt.Contains(Path.GetDirectoryName(Path.GetFullPath(d))!))
    .Select(d => $"Die Schrift {Path.GetRelativePath(wurzel, d)} steht nicht im Verzeichnis."));

if (File.Exists(Path.Combine(ordner, "PdfSharp.WPFonts.dll")))
{
    fehler.Add("PdfSharp.WPFonts.dll enthält Schriften von Microsoft und darf nicht mitgeliefert werden.");
}

if (fehler.Count > 0)
{
    Console.Error.WriteLine("Lizenzverzeichnis unvollständig (installer/lizenzen/verzeichnis.json):");
    fehler.ForEach(f => Console.Error.WriteLine($"- {f}"));
    return 1;
}

var ziel = Path.Combine(ordner, "Lizenzen", "Lizenzen-Dritter.txt");
Directory.CreateDirectory(Path.GetDirectoryName(ziel)!);
using (var datei = new StreamWriter(ziel, append: false, new UTF8Encoding(true)) { NewLine = "\r\n" })
{
    datei.WriteLine("Wechselrichter-Assistent: Lizenzen Dritter");
    datei.WriteLine();
    datei.WriteLine("Die App enthält die folgenden Pakete und Schriften. Die Zahlen in Klammern nennen die Texte weiter unten.");
    datei.WriteLine("SQLite selbst (e_sqlite3) ist gemeinfrei.");
    datei.WriteLine();
    datei.Write(liste.ToString().ReplaceLineEndings("\r\n"));
    for (var i = 0; i < texte.Count; i++)
    {
        datei.WriteLine();
        datei.WriteLine(new string('=', 78));
        datei.WriteLine($"Text {i + 1}");
        datei.WriteLine(new string('=', 78));
        datei.WriteLine();
        datei.WriteLine(texte[i].ReplaceLineEndings("\r\n"));
    }
}

Console.WriteLine($"{ausgeliefert.Count} Pakete, {schriften.Count} Schriften, {texte.Count} Lizenztexte: {ziel}");
return 0;

JsonNode Lies(string pfad) => JsonNode.Parse(File.ReadAllText(pfad))!;

void Nimm(string titel, JsonNode eintrag, IEnumerable<string> dateien)
{
    var lizenz = (string)eintrag["lizenz"]!;
    if (!erlaubt.Contains(lizenz))
    {
        fehler.Add($"{titel}: Die Lizenz {lizenz} ist nicht erlaubt.");
    }

    var nummern = new List<int>();
    foreach (var datei in dateien)
    {
        if (!File.Exists(datei))
        {
            fehler.Add($"{titel}: Der Lizenztext {datei} fehlt.");
            continue;
        }

        // Gleiche Texte stehen nur einmal in der Datei.
        var text = File.ReadAllText(datei).ReplaceLineEndings("\n").Trim('\n', ' ');
        if (!texte.Contains(text))
        {
            texte.Add(text);
        }

        nummern.Add(texte.IndexOf(text) + 1);
    }

    liste.AppendLine($"- {titel}: {lizenz} ({string.Join(", ", nummern)})");
}
