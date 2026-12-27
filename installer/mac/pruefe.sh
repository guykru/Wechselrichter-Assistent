#!/bin/bash
# Prüft das DMG auf einem frischen Mac: installieren, Signatur, Selbsttest, Start, Daten nach erneutem Installieren.
# Nur für den GitHub-Lauf, denn er arbeitet mit den echten Ordnern des Benutzers.
#
# Aufruf: installer/mac/pruefe.sh <DMG> <Ordner für Bildschirmfotos>
set -euo pipefail
[ "${GITHUB_ACTIONS:-}" = true ] || { echo "Nur im GitHub-Lauf." >&2; exit 2; }

hier=$(cd "$(dirname "$0")" && pwd)
dmg=$1
bilder=$2
name="Wechselrichter-Assistent"
app="/Applications/$name.app"
programm="$app/Contents/MacOS/WrAssistent.App"
daten="$HOME/Library/Application Support/$name"
version=$(sed -n 's:.*<Version>\(.*\)</Version>.*:\1:p' "$hier/../../src/WrAssistent.App/WrAssistent.App.csproj")
mkdir -p "$bilder"

fehler() { echo "FEHLER $1" >&2; exit 1; }
ok() { echo "OK $1"; }

installiere() {
  local ort
  ort=$(mktemp -d)
  hdiutil attach "$dmg" -nobrowse -readonly -mountpoint "$ort" > /dev/null
  [ "$(readlink "$ort/Programme")" = /Applications ] || fehler "Der Verweis auf «Programme» fehlt"
  [ -s "$ort/Zuerst lesen.txt" ] || fehler "Die Anleitung fehlt"
  rm -rf "$app"
  ditto "$ort/$name.app" "$app"
  hdiutil detach "$ort" > /dev/null
  codesign --verify --deep --strict "$app" || fehler "Die Signatur stimmt nicht"
  [ "$(plutil -extract CFBundleShortVersionString raw "$app/Contents/Info.plist")" = "$version" ] \
    || fehler "Falsche Version"
  [ -s "$app/Contents/Resources/Lizenzen/Lizenzen-Dritter.txt" ] || fehler "Die Lizenzen fehlen"
  [ ! -e "$app/Contents/MacOS/WrAssistent.DeyeSchreiben.dll" ] || fehler "Die App kann schreiben"
  ok "Installiert ist $version"
}

starte() {
  open "$app"
  sleep 15
  pgrep -f "$programm" > /dev/null || fehler "Die App läuft nicht"
  screencapture -x "$bilder/$1.png" || echo "Kein Bildschirmfoto möglich"
  ok "Die App läuft"
}

beende() {
  # Die Antwort allein sagt zu wenig: Es zählt, ob der Prozess danach weg ist.
  osascript -e "tell application \"$name\" to quit" || echo "Die App meldet einen Abbruch"
  for _ in $(seq 20); do
    pgrep -f "$programm" > /dev/null || { ok "Die App schliesst sich"; return; }
    sleep 1
  done
  screencapture -x "$bilder/offen-geblieben.png" || true
  fehler "Die App schliesst sich nicht"
}

[ ! -e "$daten" ] || fehler "Der Mac ist nicht frisch"

installiere
"$programm" --selbsttest "$bilder/selbsttest.log" || { cat "$bilder/selbsttest.log"; fehler "Selbsttest"; }
cat "$bilder/selbsttest.log"
[ ! -e "$daten" ] || fehler "Der Selbsttest rührt den Datenordner an"

starte 1-erster-start
beende
[ -s "$daten/daten.db" ] || fehler "Die Datenbank fehlt in $daten"
dotnet run "$hier/../Updateprobe.cs" -- anlegen

installiere
starte 2-nach-update
beende
dotnet run "$hier/../Updateprobe.cs" -- pruefen
echo "Alles bestanden"
