# Geräteinfo: mehr Informationen vom Wechselrichter

**Ziel:** Ein eigener Reiter «Geräteinfo» zeigt alles, was sich verlässlich auslesen lässt: Firmware, Nennleistung, Zustand, Meldungen im Klartext, Temperaturen, Energie, Batterie, Solareingänge, Netz und Uhrzeit. Die App liest nur (Funktionscode 3).

**Status aller Werte: offen**, bis sie am Gerät mit dem Display verglichen sind. Der Testbericht führt sie dafür auf, ohne Seriennummer.

## Aufbau

1. `Geraetemeldungen` (DeyeLesen): Warn- und Fehlerbits in eigene Worte übersetzen. Ein unbekanntes Bit wird mit seiner Nummer gezeigt, nie verschwiegen.
2. `Geraeteinfo.Deute` (DeyeLesen): Register in Gruppen mit Name und Wert. Fehlende oder unmögliche Werte heissen «nicht gelesen».
3. `Ausleser.InfoAsync`, `Sitzung.InfoAsync`: Blöcke zu höchstens 16 Registern, nur bei bekanntem Modell. Die Uhr kommt zuletzt, damit der Vergleich mit dem Laptop stimmt.
4. `Testbericht`: Abschnitt GERÄTEINFO samt Rohwerten.
5. `GeraeteinfoModell`, `GeraeteinfoAnsicht`: Reiter zwischen «Gerät auslesen» und «Live», mit der gespeicherten Verbindung.

## Register

Quellen: Deye-Protokoll für dreiphasige Hybridgeräte V100 (P), ha-solarman `deye_p3.yaml` (H), Deye-Handbücher SUN-3-12K und SUN-14-20K-SG05LP3-EU-SM2 (B).

| Register | Bedeutung | Einheit | Quelle |
| --- | --- | --- | --- |
| 2 | Protokollversion | Haupt- und Nebenteil | P, H |
| 14, 15, 11 | Firmware MAIN | hexadezimal | H, Schreibweise wie am Display laut B |
| 17, 18 | Firmware HMI | hexadezimal | H, B |
| 20, 21 | Nennleistung | 0.1 W | P, H |
| 22 | Anzahl MPPT (Bits 8 bis 11), Phasen (Bits 0 bis 3) | | H |
| 62 bis 64 | Uhr: Jahr ab 2000 und Monat, Tag und Stunde, Minute und Sekunde | | P, H |
| 210, 212, 213 | BMS: Ladespannung, erlaubter Lade- und Entladestrom | NV 0.01 V, HV 0.1 V, 1 A | P, H |
| 220, 221, 223 | BMS: Alarm, Fehler, Protokoll | | P, H |
| 500 | Zustand | | P, H |
| 514 bis 519 | Batterie geladen und entladen, heute und gesamt | 0.1 kWh | P, H |
| 520 bis 525 | Netzbezug und Einspeisung, heute und gesamt | 0.1 kWh | P, H |
| 526 bis 528 | Verbrauch, heute und gesamt | 0.1 kWh | P, H |
| 529, 534, 535 | Solarertrag, heute und gesamt | 0.1 kWh | P, H |
| 540, 541, 586 | Temperatur Leistungsteil, Kühlkörper, Batterie | 0.1 °C, 1000 = 0 °C | P, H |
| 551, 552 | Ein/Aus, Relais Netz (Bit 2) und Generator (Bit 3) | | P, H |
| 553, 554 | Warnungen | Bits | P, H |
| 555 bis 558 | Fehler, F-Nummer = Bit + 1 | Bits | P, H, B |
| 587, 588, 592 | Batterie: Spannung, Ladestand, Kapazität | NV 0.01 V, HV 0.1 V, 1 %, 1 Ah | P, H |
| 591, bei HV auch 594 | Batteriestrom, positiv entlädt | 0.01 A | P, H |
| 598 bis 600, 609 | Netzspannung je Phase, Frequenz | 0.1 V, 0.01 Hz | P, H |
| 672 bis 683 | Solareingänge: Leistung, Spannung, Strom | 1 W (HV 10 W), 0.1 V, 0.1 A | P, H |

Die Firmware MAIN und HMI merkt sich die App für die Übersicht aller Anlagen, siehe [plan-firmware.md](plan-firmware.md).

## Bewusst weggelassen

- Netzcode: Die bekannte Liste zu Register 182 ist unvollständig. Er bleibt «von Hand prüfen».
- Gesundheit der Batterie (Register 224): Die Einheit ist nicht belegt.
