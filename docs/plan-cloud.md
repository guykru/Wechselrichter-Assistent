# Plan Deye Cloud und Solarman

**Ziel:** Der Installateur sieht die Anlagen aus seinen Konten bei Deye Cloud und Solarman in der App und übernimmt
seine bisherigen Kunden von dort.

**Auftrag (Guy, 27.12.2026):** «wir lockern das», bezogen auf die Regel «komplett lokal, ohne Cloud». Und: «Ich will
die deye cloud und solarman anlagen in der app angezeigt haben. Bisherhige kunde sollen von dort importiert werden.»
Der Installateur hat bei beiden ein Installateur-Konto.

## Feste Regeln

- Nur lesen. Die Schnittstellen könnten auch Geräte steuern, Anlagen anlegen und löschen. Aufgerufen werden nur die
  vier Adressen unten, ein Test hält das fest.
- Ins Internet nur auf Knopfdruck. Ohne Anmeldung ist der Bereich leer und die App läuft wie bisher.
- An die Cloud gehen die Anmeldung und die Nummern der dortigen Anlagen. Keine Kunden, Notizen, Fotos oder
  Gerätewerte aus der App. Das Projekt `WrAssistent.Cloud` kennt darum kein anderes Projekt.
- Das Passwort wird nie gespeichert. AppId, AppSecret, Benutzer und Token liegen unter Windows im Tresor
  (DPAPI, Datei `cloud.tresor`), auf anderen Systemen nur im Speicher. Nie in Datenbank, `laptop.json`, Backup, Code
  oder Tests.
- Im Demo-Modus ist der Bereich gesperrt.
- Cloud-Werte sind keine Quelle für Sollwerte. Leistung, Batterie und Module der übernommenen Anlage bleiben leer.
- Es gibt keine neuen Pakete.

## Quellen

| | Deye Cloud | Solarman |
| --- | --- | --- |
| Dokumentation | <https://developer.deyecloud.com/start>, <https://eu1-developer.deyecloud.com/v2/api-docs> | <https://doc.solarmanpv.com/en/Documentation%20Service/OpenAPI%20Product%20Documentation> |
| Adresse | `https://eu1-developer.deyecloud.com` (Europa) | `https://globalapi.solarmanpv.com` (ausserhalb Chinas) |
| Token | `/v1.0/account/token?appId=`, Firma als `companyId` | `/account/v1.0/token?appId=`, Firma als `orgId` |
| Firmen | `/v1.0/account/info` | `/account/v1.0/info` |
| Anlagen | `/v1.0/station/list`, höchstens 200 je Seite | `/station/v1.0/list`, 50 je Seite wie im Beispiel |
| Geräte | `/v1.0/station/device` | `/station/v1.0/device`, höchstens 200 je Seite |
| Grenzen | keine genannt | 50 Aufrufe pro Minute, Kontingent bei Geschäftskonten kostenpflichtig |

Alles sind POST-Anfragen mit JSON. Das Passwort geht als SHA-256 in Kleinbuchstaben hinüber, so verlangen es beide.
Ein Token gilt 60 Tage. Ohne Firma sieht man nur private Anlagen, darum meldet sich die App zuerst ohne an, fragt die
Firmen ab und meldet sich dann mit der Firma an. Bei mehreren Firmen wählt der Installateur.

## Verglichene Wege

1. **Eigener Bereich «Cloud» mit Auswahl (gebaut).** Der Installateur sieht zuerst alles und entscheidet je Anlage.
2. Alles automatisch übernehmen. Weniger Klicks, aber falsche und doppelte Kunden landen ungefragt in der Datenbank.
3. Laufender Abgleich im Hintergrund. Braucht dauernd Internet und verbraucht das Kontingent bei Solarman.

## So geht die Übernahme

- Vorgeschlagen ist der Name des Eigentümers, sonst der Name der Anlage. Er lässt sich vorher ändern. Heisst genau
  ein Kunde in der App schon so, ist er vorgewählt.
- Gleicher Name und gleiches Telefon in derselben Übernahme ergeben einen Kunden mit mehreren Anlagen.
- Die Seriennummer kommt von den Geräten der Anlage, je Anlage ein Aufruf. Bei mehreren Wechselrichtern bleibt sie leer
  und eine Meldung nennt die Anlage.
- Steht die Seriennummer schon bei einer Anlage der App, wird diese nur verknüpft und nichts Doppeltes angelegt.
- Alles oder nichts: Erst wenn alle Geräte abgefragt sind, wird in einer Transaktion gespeichert.
- Migration 009, Tabelle `cloud_anlagen` (Anbieter, Nummer, Anlage). Damit erkennt die App Übernommenes wieder.

## Offen

- Beide Schnittstellen sind nicht mit einem echten Konto getestet.
- Die Dokumentationen nennen keine Einheit für `generationPower`. Die App nimmt Watt an und schreibt das dazu.
- Welche Fehlercodes Deye verwendet: Die Liste im Portal ist leer. Angenommen sind dieselben wie bei Solarman.
- Preis des API-Zugangs bei Solarman.
- Nicht übernommen, weil die Schnittstellen es nicht liefern: E-Mail, genaues Modell.
- Richtungen von Batterie und Netz fehlen in der Liste, darum zeigt die App nur Solarleistung und Batteriestand.

## Aufgaben

1. **Abruf.** `src/WrAssistent.Cloud`: `Cloudzugang` mit `MeldeAn`, `Anlagen`, `Geraete`. Tests mit nachgestelltem
   Netz: genaue Adressen und Inhalte, Seiten, fehlende Felder, Fehlertexte, Kontingent, keine fremde Adresse.
2. **Datenbank.** Migration 009, `CloudSpeicher.Zuordnung` und `Uebernimm` (eine Transaktion). Tests: Umstellung von
   Stand 8, Abbruch lässt nichts zurück, Löschen der Anlage löst die Verknüpfung.
3. **Tresor.** `PasswortTresor` mit eigener Datei und eigenem Zweck, `Cloudablage` für die Sitzungen.
4. **Bereich «Cloud».** `CloudModell` mit einem `Cloudkonto` je Anbieter, `CloudAnsicht`, Text unter «Datenschutz».
5. **Prüfen.** Beide Varianten, Bilder hell und dunkel, Abhängigkeitstest für das neue Projekt.

## Worauf die Prüfung achtet

- Eigentümer, Telefon, Adresse oder Ladestand fehlen: Die Anlage erscheint trotzdem.
- Anmeldung abgelaufen: klare Meldung, die Felder bis auf das Passwort sind noch ausgefüllt.
- Verbindung reisst mitten in der Übernahme ab: nichts gespeichert, Auswahl bleibt.
- Zweimal übernehmen: keine Doppel.
- Seite während des Abrufs verlassen: kein Absturz, nichts gespeichert.
