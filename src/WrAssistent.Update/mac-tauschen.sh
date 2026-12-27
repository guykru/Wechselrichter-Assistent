# Wartet, bis die App zu ist, tauscht sie aus und öffnet sie wieder. Läuft weiter, wenn die App endet.
# Aufruf: <installierte App> <Prozessnummer der App>
exec < /dev/null > /dev/null 2>&1
app=$1
prozess=$2
neben="$(dirname "$app")/.$(basename "$app" .app)-Update"

for _ in $(seq 240); do
  kill -0 "$prozess" || break
  sleep 0.5
done
# Die App blieb offen, etwa wegen einer Rückfrage. Dann bleibt alles, wie es war.
if kill -0 "$prozess"; then
  rm -rf "$neben"
  exit 1
fi

getauscht=nein
if mv "$app" "$neben/alt.app"; then
  if mv "$neben/neu.app" "$app"; then
    getauscht=ja
  else
    # Nur wenn die alte App wieder an ihrem Ort ist, darf der Ordner weg.
    mv "$neben/alt.app" "$app" || exit 1
  fi
fi
rm -rf "$neben"
open "$app"
if [ "$getauscht" = nein ]; then
  osascript -e 'display alert "Das Update hat nicht geklappt" message "macOS hat das Ersetzen der App nicht erlaubt. Die bisherige Version ist noch da."'
fi
