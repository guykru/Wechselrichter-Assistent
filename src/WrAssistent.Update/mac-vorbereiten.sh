# Legt die neue App geprüft neben die installierte. An der installierten ändert sich hier noch nichts.
# Aufruf: <DMG> <installierte App>
set -euo pipefail
dmg=$1
app=$2
neben="$(dirname "$app")/.$(basename "$app" .app)-Update"
ort=$(mktemp -d)
fertig=nein

raeume() {
  hdiutil detach "$ort" -force > /dev/null 2>&1 || true
  rmdir "$ort" 2> /dev/null || true
  [ "$fertig" = ja ] || rm -rf "$neben"
}
trap raeume EXIT

kennung() { plutil -extract CFBundleIdentifier raw "$1/Contents/Info.plist"; }

rm -rf "$neben"
mkdir "$neben"
hdiutil attach "$dmg" -nobrowse -readonly -noautoopen -mountpoint "$ort" > /dev/null
neu=("$ort"/*.app)
[ ${#neu[@]} -eq 1 ] && [ -d "${neu[0]}" ] || { echo "Im DMG liegt nicht genau eine App." >&2; exit 1; }
[ "$(kennung "${neu[0]}")" = "$(kennung "$app")" ] || { echo "Im DMG liegt eine andere App." >&2; exit 1; }
ditto "${neu[0]}" "$neben/neu.app"
codesign --verify --deep --strict "$neben/neu.app"
fertig=ja
