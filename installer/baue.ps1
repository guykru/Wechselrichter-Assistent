# Baut installer/Output/Wechselrichter-Assistent-Setup-<Version>.exe. Braucht Windows, PowerShell 7, das .NET-SDK
# und Inno Setup 6.
param(
    # Nur für den Updatetest. Sonst gilt die Version aus WrAssistent.App.csproj.
    [string] $Version
)

$ErrorActionPreference = 'Stop'
$PSNativeCommandUseErrorActionPreference = $true

$wurzel = Split-Path $PSScriptRoot
$publish = Join-Path $wurzel 'publish'
$ausgabe = Join-Path $PSScriptRoot 'Output'
$inno = Join-Path ${env:ProgramFiles(x86)} 'Inno Setup 6'

if (Test-Path $publish) { Remove-Item $publish -Recurse -Force }
New-Item $ausgabe -ItemType Directory -Force | Out-Null

$eigenschaften = @(if ($Version) { "-p:Version=$Version" })
dotnet publish (Join-Path $wurzel 'src/WrAssistent.App') -c Release -r win-x64 --self-contained -o $publish @eigenschaften
dotnet run (Join-Path $PSScriptRoot 'Lizenzen.cs') -- $publish

$deutsch = Get-Content (Join-Path $inno 'Languages/German.isl') -Raw -Encoding utf8
if ($deutsch.Contains([char]0xFFFD)) { throw 'German.isl ist nicht in UTF-8.' }
$deutsch.Replace('ß', 'ss') | Set-Content (Join-Path $ausgabe 'Deutsch.isl') -Encoding utf8BOM

& (Join-Path $inno 'ISCC.exe') /Qp (Join-Path $PSScriptRoot 'setup.iss')
