# Prüft den Installer auf einem frischen Testrechner: installieren, Selbsttest, Start, Update bei offener App,
# deinstallieren. Nur für den GitHub-Lauf, denn er arbeitet mit den echten Ordnern des Benutzers.
param(
    [Parameter(Mandatory)] [string] $Alt,
    [Parameter(Mandatory)] [string] $Neu,
    # Hierhin kommen die Bildschirmfotos.
    [Parameter(Mandatory)] [string] $Bilder,
    [string] $Version = '1.10.1',
    # Prüft die getrennte Testversion statt der normalen App.
    [switch] $Schreibtest
)

$ErrorActionPreference = 'Stop'
$PSNativeCommandUseErrorActionPreference = $true
if ($env:GITHUB_ACTIONS -ne 'true') { throw 'Nur im GitHub-Lauf.' }

Add-Type -AssemblyName System.Windows.Forms, System.Drawing, UIAutomationClient, UIAutomationTypes

$name = if ($Schreibtest) { 'Wechselrichter-Assistent Schreibtest' } else { 'Wechselrichter-Assistent' }
$setup = if ($Schreibtest) { 'Wechselrichter-Assistent-Schreibtest-Setup*' } else { 'Wechselrichter-Assistent-Setup*' }
$kennung = if ($Schreibtest) { '7F1B0C3E-6A52-4D19-9C84-1E0D5A7B36F4' } else { '2A6E7C54-93D1-4C0B-8E3F-5B7D1F90C2A8' }
$programm = Join-Path $env:LOCALAPPDATA "Programs\$name"
$exe = Join-Path $programm 'WrAssistent.App.exe'
$daten = Join-Path $env:LOCALAPPDATA $name
$startmenue = Join-Path ([Environment]::GetFolderPath('Programs')) "$name.lnk"
$desktop = Join-Path ([Environment]::GetFolderPath('Desktop')) "$name.lnk"
$eintrag = "HKCU:\Software\Microsoft\Windows\CurrentVersion\Uninstall\{$kennung}_is1"
$still = '/VERYSILENT', '/SUPPRESSMSGBOXES', '/NORESTART'
New-Item $Bilder -ItemType Directory -Force | Out-Null

function Verlange($bedingung, [string] $meldung) {
    if (-not $bedingung) { throw $meldung }
    Write-Host "OK $meldung"
}

function Fotografiere([string] $name) {
    $flaeche = [System.Windows.Forms.Screen]::PrimaryScreen.Bounds
    $bild = [System.Drawing.Bitmap]::new($flaeche.Width, $flaeche.Height)
    $zeichnung = [System.Drawing.Graphics]::FromImage($bild)
    $zeichnung.CopyFromScreen($flaeche.Location, [System.Drawing.Point]::Empty, $flaeche.Size)
    $bild.Save((Join-Path $Bilder "$name.png"))
    $zeichnung.Dispose()
    $bild.Dispose()
}

# Alle Texte in den Fenstern von Inno Setup. Die Programme laufen als Kindprozess mit der Endung «.tmp».
function Lies-Dialog([string] $prozess, [string] $erwartet) {
    $alle = [System.Windows.Automation.Condition]::TrueCondition
    $texte = @()
    $ende = (Get-Date).AddSeconds(30)
    while (-not ($texte -match $erwartet) -and (Get-Date) -lt $ende) {
        Start-Sleep -Seconds 1
        $nummern = @(Get-Process | Where-Object ProcessName -like $prozess).Id
        $texte = @([System.Windows.Automation.AutomationElement]::RootElement.FindAll('Children', $alle) |
            Where-Object { $_.Current.ProcessId -in $nummern } |
            ForEach-Object { $_.Current.Name; $_.FindAll('Descendants', $alle) | ForEach-Object { $_.Current.Name } } |
            Where-Object { $_ })
    }

    $texte | ForEach-Object { Write-Host "  | $_" }
    Verlange ($texte -match $erwartet) "Der Dialog nennt «$erwartet»"
    Verlange (-not ($texte -match 'ß')) 'Der Dialog schreibt ss'
}

function Beende([string] $prozess) {
    Get-Process | Where-Object ProcessName -like $prozess | Stop-Process -Force
    Start-Sleep -Seconds 2
}

function Installiere([string] $setup, [string] $version) {
    Write-Host "== $setup installieren"
    $lauf = Start-Process $setup -ArgumentList $still -Wait -PassThru
    Verlange ($lauf.ExitCode -eq 0) "Setup endet mit 0 (ist $($lauf.ExitCode))"
    # Der Eintrag unter HKCU zeigt: für diesen Benutzer, nicht für den ganzen Rechner.
    Verlange ((Get-ItemProperty $eintrag).DisplayVersion -eq $version) "Installiert ist $version"
    Verlange ((Get-Item $exe).VersionInfo.FileVersion -eq "$version.0") "Das Programm hat die Version $version"
    Verlange (Test-Path $startmenue) 'Der Eintrag im Startmenü ist da'
    Verlange (-not (Test-Path $desktop)) 'Ohne Auswahl entsteht kein Symbol auf dem Desktop'
    Verlange ((Test-Path (Join-Path $programm 'WrAssistent.DeyeSchreiben.dll')) -eq [bool]$Schreibtest) `
        'Schreiben kann nur die Testversion'
    Verlange (Test-Path (Join-Path $programm 'Lizenzen\Lizenzen-Dritter.txt')) 'Die Lizenzen sind dabei'
}

function Teste-Selbst {
    Write-Host '== Selbsttest'
    $protokoll = Join-Path $env:RUNNER_TEMP 'selbsttest.log'
    $lauf = Start-Process $exe -ArgumentList '--selbsttest', "`"$protokoll`"" -Wait -PassThru
    if (Test-Path $protokoll) { Get-Content $protokoll | Write-Host }
    Verlange ($lauf.ExitCode -eq 0) "Selbsttest endet mit 0 (ist $($lauf.ExitCode))"
}

# Startet die App normal und wartet, bis der Text im Fenster steht. Ein Fenster allein genügt nicht: Auch die
# Seite «Die App kann nicht starten» wäre eines.
function Starte-App([string] $text) {
    $app = Start-Process $exe -PassThru
    $bedingung = [System.Windows.Automation.PropertyCondition]::new(
        [System.Windows.Automation.AutomationElement]::NameProperty, $text)
    $gefunden = $null
    $ende = (Get-Date).AddSeconds(60)
    while (-not $gefunden -and -not $app.HasExited -and (Get-Date) -lt $ende) {
        Start-Sleep -Milliseconds 500
        $app.Refresh()
        if ($app.MainWindowHandle -ne 0) {
            $fenster = [System.Windows.Automation.AutomationElement]::FromHandle($app.MainWindowHandle)
            $gefunden = $fenster.FindFirst([System.Windows.Automation.TreeScope]::Descendants, $bedingung)
        }
    }

    if (-not $gefunden) { Fotografiere 'fehler' }
    Verlange $gefunden "Im Fenster steht «$text»"
    Start-Sleep -Seconds 5
    $app.Refresh()
    Verlange (-not $app.HasExited) 'Die App läuft weiter'
    return $app
}

function Schliesse-App($app) {
    $app.CloseMainWindow() | Out-Null
    Verlange ($app.WaitForExit(20000)) 'Die App schliesst sich'
    Verlange ($app.ExitCode -eq 0) "Die App endet mit 0 (ist $($app.ExitCode))"
}

function Probiere([string] $was) {
    $eigenschaften = @(if ($Schreibtest) { '-p:Schreibtest=true' })
    dotnet run (Join-Path $PSScriptRoot 'Updateprobe.cs') @eigenschaften -- $was
}

Verlange (-not (Test-Path $daten)) 'Der Testrechner ist frisch'

Write-Host '== Assistent von Hand geöffnet'
Start-Process $Neu
Lies-Dialog $setup 'Symbol auf dem Desktop'
Fotografiere '1-setup'
Beende $setup
Verlange (-not (Test-Path $programm)) 'Ohne Klick wird nichts installiert'

Installiere $Alt '0.9.0'
Teste-Selbst
Verlange (-not (Test-Path $daten)) 'Der Selbsttest rührt den Datenordner nicht an'

Write-Host '== Erster Start'
$app = Starte-App 'Erfasse deine erste Anlage'
Fotografiere '2-erster-start'
Schliesse-App $app
Probiere anlegen

Write-Host '== Update bei offener App'
$app = Starte-App 'Haus Beispiel'
Installiere $Neu $Version
Verlange $app.HasExited 'Der Installer hat die offene App geschlossen'
Teste-Selbst
Probiere pruefen
$app = Starte-App 'Haus Beispiel'
Fotografiere '3-nach-update'

# So ruft die App ihr Update auf, siehe GithubUpdates.StarteSetup. Danach muss sie wieder offen sein. Ohne -Wait,
# denn das wartet auch auf die App, die das Setup öffnet.
Write-Host '== Update aus der App'
Schliesse-App $app
$lauf = Start-Process $Neu -ArgumentList '/SILENT', '/NORESTART', '/NEUSTART=ja' -PassThru
Verlange ($lauf.WaitForExit(180000)) 'Das Setup wird fertig'
Verlange ($lauf.ExitCode -eq 0) "Setup endet mit 0 (ist $($lauf.ExitCode))"
$app = $null
$ende = (Get-Date).AddSeconds(60)
while (-not $app -and (Get-Date) -lt $ende) {
    Start-Sleep -Seconds 1
    $app = Get-Process 'WrAssistent.App' -ErrorAction SilentlyContinue | Where-Object MainWindowHandle -ne 0 | Select-Object -First 1
}

if (-not $app) { Fotografiere 'fehler' }
Verlange $app 'Das Setup hat die App wieder geöffnet'
# Ohne das kennt ein so gefundener Prozess später seinen Exitcode nicht.
$null = $app.Handle
Start-Sleep -Seconds 5
Fotografiere '3-update-aus-der-app'

Write-Host '== Deinstallieren'
$deinstallieren = Join-Path $programm 'unins000.exe'
Start-Process $deinstallieren -ArgumentList $still -Wait
Verlange (Test-Path $exe) 'Solange die App offen ist, wird nichts entfernt'
Schliesse-App $app

Start-Process $deinstallieren
Lies-Dialog '_unins*' 'Backups bleiben erhalten'
Fotografiere '4-deinstallieren'
Beende '_unins*'
Verlange (Test-Path $exe) 'Ohne Bestätigung wird nichts entfernt'

$lauf = Start-Process $deinstallieren -ArgumentList $still -Wait -PassThru
Verlange ($lauf.ExitCode -eq 0) "Deinstallieren endet mit 0 (ist $($lauf.ExitCode))"
Verlange (-not (Test-Path $programm)) 'Der Programmordner ist weg'
Verlange (-not (Test-Path $startmenue)) 'Der Eintrag im Startmenü ist weg'
Verlange (-not (Test-Path $eintrag)) 'Der Eintrag in den Einstellungen ist weg'
Probiere pruefen
Write-Host 'Alles bestanden'
