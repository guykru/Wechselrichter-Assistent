# Englische Menünamen für die 11 Schritte

26\. Dez. 2026

**Stand: offen.** Die Namen stammen aus zwei englischen Deye-Handbüchern. Ob es die richtigen sind, steht erst fest, wenn die verbauten Modelle bekannt sind (Frage 2).

| Schritt | Seite am Display | 12 kW Niedervolt | 30 und 50 kW Hochvolt |
| --- | --- | --- | --- |
| 1. Sperre aufheben | Basic Setting | Lock out all changes | Gleich |
| 2. Batterie | Battery Setting, Batt Mode | Lithium, Batt Capacity, Max A Charge, Max A Discharge, Activate Battery | Gleich, aber «Activate Battery» nicht gefunden |
| 3. Netzladung | Battery Setting, Batt Set2 | Grid Charge, A, Grid Signal | Gleich |
| 4. Batterie schwach | Battery Setting, Batt Set3 | Low Batt | Gleich |
| 5. Arbeitsmodus | System Work Mode, Work Mode1 | Zero Export To CT, Solar Sell, LoadFirst, Max Solar Power | Gleich |
| 6. Nutzungszeiten | System Work Mode, Work Mode2 | Time Of Use, Grid Charge, Batt | Gleich |
| 7. Wochentage | System Work Mode, Work Mode4 | Mon bis Sun | Gleich |
| 8. Netzcode | Grid Setting, Grid Set1 | Grid Mode, Phase Type, Grid Level | Gleich |
| 9. Cosinus phi | Grid Setting, Grid Set2 und Grid Set5 | PF (Grid Set2), V(Q), Q1, Q4 (Grid Set5) | Gleich |
| 10. Signalinsel-Modus | Advanced Function, Func Set1 | **Neutral to earth bonding**, bei älterer Firmware Signal island mode | Signal Island Mode |
| 11. Modbus-Adresse | Advanced Function, Paral. Set3 | Modbus SN | Gleich |
| Zusatz: weiterer Wechselrichter | Gen Port Use | Micro Inv Input | Gleich |

## Was dabei auffällt

- **Schritt 10 heisst je nach Firmware anders.** Das 12-kW-Handbuch schreibt, der frühere Name sei «Signal island mode». Die App muss beide Namen zeigen.
- **Grid Signal** dient laut beiden Handbüchern dazu, einen Generator am Netzanschluss zu starten und zu stoppen. Die Antwort auf Frage 14 lautet «ein». Offen ist, wozu das bei Anlagen ohne Generator dient.
- **Batt Capacity** ist im Hochvolt-Handbuch als «Reserved» beschrieben. Offen ist, ob der Wert von 100 Ah dort etwas bewirkt.
- **Höchststrom des Geräts:** 240 A beim 12-kW-Modell, 50 A bei 29.9 bis 50 kW. Das sind Grenzen des Wechselrichters, keine Sollwerte für die Batterie.
- **Q4 ist negativ:** Das Bild im Hochvolt-Handbuch zeigt Q1 mit 44 % und Q4 mit −44 %.

## Quellen

- Niedervolt: [SUN-(3-12)K-SG05LP3-EU-SM2, englisch, 02.11.2026](https://www.deyeinverter.com/deyeinverter/2026/12/02/B-Manual-SUN--3-12-K-SG05LP3-EU-SM2-30240301004732-20261102-en.pdf), Kapitel 5
- Hochvolt: [SUN-29.9-50K-SG01HP3-EU-BM4, englisch, v2.4.11](https://www.deyeinverter.com/deyeinverter/2025/06/13/rand/2817/%E3%80%90b%E3%80%9130240301003785%20%E4%BD%BF%E7%94%A8%E8%AF%B4%E6%98%8E%E4%B9%A6-%E5%82%A8%E8%83%BD%E4%B8%89%E7%9B%B8-sun-29.9-50k-sg01hp3-eu-bm4-%E5%BE%B7%E4%B8%9A%E8%8B%B1%E6%96%87-%E5%B0%81%E9%9D%A2%E5%BD%A9%E5%8D%B0-%E5%B0%81%E9%9D%A2%E5%B0%81%E5%BA%95157g-%E5%86%85%E9%A1%B570g%E9%93%9C%E7%89%88%E7%BA%B8-142.5x210mm-%E8%8B%B1%E8%AF%AD-v2.4.11.pdf), Kapitel 5

Die Namen wurden aus dem Text der Handbücher gelesen, nicht am Bild geprüft. Vor dem Einbau in die App werden Schreibweise und Seitenzahlen am Bild kontrolliert.
