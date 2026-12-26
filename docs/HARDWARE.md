# Ograniczenia elektryczne

**2.1** — bez zmian PCB. [Budżet toru i ograniczenia IDDR](MEASUREMENT_ACCURACY.md). Rezerwa 42 ns pozostaje założeniem.

Wyłącznie Primer 20K GW2A-LV18PG256C8/I7 C, Lite Dock i PCB 1.1. [Tabela połączeń](../hardware/PCB-1.1.md). V1 i V2 mają takie same IO_LOC. Zidentyfikowane sieci nie potwierdzają obsady elementów konkretnej płytki.

- U1/U2 [SN74AHCT245](https://www.ti.com/lit/ds/symlink/sn74ahct245.pdf): 5 V stale, DIR do 3,3 V przez R2/R1 5 kΩ, A→B. /OE wysokie przez R14/R13 10 kΩ. R7…10 33 Ω, R17…24 na PCB opisane 0 Ω, BOM dopuszcza 33 Ω.
- U3 [SN74LVC8T245](https://www.ti.com/lit/ds/symlink/sn74lvc8t245.pdf) VCCA=3,3 V, VCCB=5 V stałe. R11/R12 po 10 kΩ podciągają /OE i DIR do 3,3 V. DIR=1 zapis A→B; 0 odczyt. R3…6 33 Ω. Obie strony niewykorzystanych kanałów są na masie: sprawdzić brak prądu przy zmianie kierunku. Nie sterować z DIAG.
- U4 [MIC94090](https://www.microchip.com/en-us/product/mic94090): wysokie EN podaje +5 V na pin 9, C6 100 nF i D1 z R15 1 kΩ. R16 10 kΩ do masy, K14 w V2 DOWN. Brak sprzężenia zwrotnego o napięciu, prądzie i obecności pamięci. Zgaszona dioda nie dowodzi 0 V. Przed konfiguracją FPGA działają zewnętrzne rezystory i zachowanie układu w czasie ładowania, nie logika RTL.
- **Ryzyko poziomów logicznych**: [MB81464](https://treasures.scss.tcd.ie/hardware/TCD-SCSS-T.20251022.006/Fujitsu-MB81464-4Kx4-DRAM-datasheet.pdf) gwarantuje VOH min 2,4 V przy −5 mA. U3 na wejściu strony B wymaga VIH ≥0,7·VCCB, czyli 3,5 V przy 5 V. To nie oznacza, że każdy egzemplarz zawiedzie przy małym obciążeniu; nie ma jednak gwarancji katalogowej. Zmierzyć rzeczywisty VOH na B i rozrzut. Nie interpretować systematycznego FAIL jako wady kości, jeśli nie ma zapasu. Program nie podniesie VOH.
- V2 nie wymaga przeróbki PCB do uruchomienia. Nie gwarantuje jednak braku pasożytniczego zasilania w każdej fazie konfiguracji ani odporności na odwrotne włożenie. Po wyłączeniu wyjścia buforów są Hi-Z, nie wymuszają wysokiego stanu na pinach samej pamięci. Przy starcie przed aktywacją U1/U2 wejścia DUT mogą pływać. Ocenę oscyloskopową wykonać przed użyciem cennych układów.
