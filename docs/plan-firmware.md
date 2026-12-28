# Plan Firmware-Übersicht

**Ziel:** Der Installateur sieht, welche Anlage welche Firmware hat, trägt die von Deye bestätigte Version ein und bekommt eine fertige Anfrage an den Deye-Support, die er selbst abschickt.

**Auftrag:** Guy, 28.12.2026 («Ja»). Suchen, Herunterladen und Installieren von Firmware gehört **nicht** dazu.

**Aufbau:** Eine Seite «Firmware», erreichbar über einen Knopf bei «Kunden» und über «Geräteinfo». Die App merkt sich den Stand beim Lesen. Eine eigene Seite statt eines siebten Bereichs, weil die Kopfzeile bei grosser Schrift voll ist.

## Feste Regeln

- Nur lesen. Nichts in diesem Plan schreibt auf ein Gerät oder geht ins Internet.
- Die App bringt keine «aktuelle Version» mit. Jede bestätigte Version trägt der Installateur ein, mit Pflichtangabe, woher sie stammt.
- Verglichen wird nur auf Gleichheit. Ob eine andere Version neuer oder älter ist, sagt die App nicht.
- Die Anfrage enthält Gerät, Seriennummer und Versionen, nie Name oder Adresse des Kunden.
- Keine neuen Pakete. Migrationen 001 bis 009 bleiben, wie sie sind.

## Quellen

- MAIN aus den Registern 14, 15, 11 und HMI aus 17, 18: [plan-geraeteinfo.md](plan-geraeteinfo.md). Status **offen**, bis sie mit dem Display verglichen sind.
- Schreibweise am Display (MAIN drei, HMI zwei Vierergruppen) und die Adresse service@deye.com.cn: [Deye-Handbuch SUN-3-12K-SG05LP3-EU-SM2](https://www.deyeinverter.com/deyeinverter/2026/12/02/B-Manual-SUN--3-12-K-SG05LP3-EU-SM2-30240301004732-20261102-en.pdf). Die Adresse lässt sich ändern.

## Aufgaben

1. **Lesen.** `Firmwareversion(Main, Hmi)` in DeyeLesen: `Lies(register)` (null, wenn ein Register fehlt), `Ordne(text, gruppen)` für getippte Versionen. `Geraet.Version`.
2. **Datenbank.** Migration `010_firmware.sql`, `FirmwareSpeicher`: `Merke(Firmwarestand)`, `Staende()`, `Freigaben()`, `Speichere(neu, alt)`, `Loesche`. Ein Stand je Anlage, der neuste. Eine Freigabe je Modell und Bezeichnung.
3. **Merken.** Unter «Geräteinfo» nach dem Lesen, bei «Gerät auslesen» mit «Übernehmen», bei der Kontrolle mit dem Abschluss. Nie bei fremder Seriennummer.
4. **Vergleich.** `Firmwarevergleich.Beurteile(anlage, stand, freigaben)`: Update prüfen, stimmt überein, kein Vergleich, nicht gelesen.
5. **Seite.** `FirmwareModell`, `FirmwareAnsicht`: Übersicht, bestätigte Versionen, Anfrage (`Supportanfrage`, Englisch oder Deutsch, kopieren oder E-Mail-Programm öffnen).
6. **Prüfen.** Beide Varianten (`Release` und `-p:Schreibtest=true`), Bilder ansehen.

## Worauf die Prüfung achtet

- Derselbe Leistungstyp gibt es als verschiedene Geräte: Eine Freigabe kann nur für eine Bezeichnung laut Typenschild gelten. Die genauere geht vor. Fehlt die Bezeichnung bei der Anlage, vergleicht die App nicht.
- Gerät ersetzt: Der Stand des alten Geräts zählt nicht mehr.
- Version anders getippt (Kleinbuchstaben, Leerschläge): gilt als gleich.
- Kein E-Mail-Programm oder zu langer Text: klare Meldung, kopieren geht immer.
- Demo-Modus: keine E-Mail, der Text beginnt mit einem Demo-Hinweis.

## Offen

- Ob die gelesenen Versionen mit dem Display übereinstimmen.
- Ob der Deye-Support über diese Adresse antwortet.
