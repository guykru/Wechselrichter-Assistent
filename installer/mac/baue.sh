#!/bin/bash
# Baut installer/Output/Wechselrichter-Assistent-<Version>-Mac.dmg. Braucht einen Mac mit Apple-Prozessor und das
# .NET-SDK. Die Schreib-Testversion gibt es für den Mac nicht.
set -euo pipefail

hier=$(cd "$(dirname "$0")" && pwd)
wurzel=$(cd "$hier/../.." && pwd)
name="Wechselrichter-Assistent"
version=$(sed -n 's:.*<Version>\(.*\)</Version>.*:\1:p' "$wurzel/src/WrAssistent.App/WrAssistent.App.csproj")
[ -n "$version" ] || { echo "Die Version fehlt in WrAssistent.App.csproj." >&2; exit 1; }

arbeit=$(mktemp -d)
trap 'rm -rf "$arbeit"' EXIT
publish="$arbeit/publish"
inhalt="$arbeit/dmg/$name.app/Contents"
ausgabe="$wurzel/installer/Output"
mkdir -p "$ausgabe" "$inhalt/Resources"

dotnet publish "$wurzel/src/WrAssistent.App" -c Release -r osx-arm64 --self-contained -o "$publish"
if [ -e "$publish/WrAssistent.DeyeSchreiben.dll" ]; then
  echo "Die normale App darf nie schreiben können." >&2
  exit 1
fi
dotnet run "$wurzel/installer/Lizenzen.cs" -- "$publish"

mv "$publish/Lizenzen" "$inhalt/Resources/Lizenzen"
mv "$publish" "$inhalt/MacOS"
sed "s/@VERSION@/$version/g" "$hier/Info.plist" > "$inhalt/Info.plist"
plutil -lint "$inhalt/Info.plist"

symbole="$arbeit/symbol.iconset"
mkdir "$symbole"
for groesse in 16 32 128 256 512; do
  sips -z $groesse $groesse "$hier/symbol-1024.png" --out "$symbole/icon_${groesse}x${groesse}.png" > /dev/null
  doppelt=$((groesse * 2))
  sips -z $doppelt $doppelt "$hier/symbol-1024.png" --out "$symbole/icon_${groesse}x${groesse}@2x.png" > /dev/null
done
iconutil -c icns "$symbole" -o "$inhalt/Resources/symbol.icns"

# Ohne Zertifikat von Apple: Die Signatur «-» belegt nur, dass nichts verändert ist, nicht von wem die App stammt.
# Ohne jede Signatur startet auf Apple-Prozessoren nichts.
codesign --force --deep --sign - "$arbeit/dmg/$name.app"
codesign --verify --deep --strict "$arbeit/dmg/$name.app"

ln -s /Applications "$arbeit/dmg/Programme"
cp "$hier/Zuerst lesen.txt" "$arbeit/dmg/"
hdiutil create -volname "$name $version" -srcfolder "$arbeit/dmg" -fs HFS+ -format UDZO -ov \
  "$ausgabe/$name-$version-Mac.dmg"
