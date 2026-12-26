# Od katalogu do harmonogramu

**Dane katalogowe.** [Fujitsu MB81464-12/-15, AC Characteristics i Notes](https://treasures.scss.tcd.ie/hardware/TCD-SCSS-T.20251022.006/Fujitsu-MB81464-4Kx4-DRAM-datasheet.pdf) oraz [katalog Fujitsu](https://bitsavers.trailing-edge.com/components/fujitsu/_dataBooks/1991_Fujitsu_Dynamic_RAM_Products.pdf#page=110):

| ns, oprócz refresh | -12 | -15 |
|---|---:|---:|
| tRAC max |120|150|
| tCAC max |60|75|
| tOEA max |30|40|
| tOFF max |25|30|
| tRAS min |120|150|
| tCAS min |60|75|
| tRC min |220|260|
| tRP min |90|100|
| tRCD min / granica dla tRAC |22 / 60|25 / 75|
| tRAH min |12|15|
| tCAH min |20|25|
| tWP, tDH min |30|35|
| refresh |4 ms|4 ms|

Dla tej rodziny po ustaleniu zasilania odczekać 200 µs i wykonać osiem RAS. [Hitachi HM50464](https://datasheet.octopart.com/HM50464P-12-Hitachi-datasheet-180018114.pdf) również podaje 256 cykli/4 ms i RAS-only, lecz występuje m.in. odmiana 200 ns. Nie należy dobierać klasy tylko po organizacji 64K×4.

**Założenia.** [Profile JSON](../profiles) to ogólne 80/100/120/150 ns, nie certyfikowane profile konkretnych partii. Budżety tCAC 40/50/60/80 i tAA 55/65/75/95 ns są projektowe; jeśli katalog nie definiuje tAA, nie jest to cytat z niego. tOE dla -15 ustawić co najmniej 40 ns (w profilu ogólnym 35 ns, dla -15 i tak decyduje ≥80 ns tCAC). Podobnie przy imporcie sprawdzić minimalne tDH; wpis w tabeli limitów nie określa bezpośrednio zbocza zwolnienia DQ. Dla każdego nowego typu należy sprawdzić także tCSH, tRSH, WCS, WCH, RWL i maksymalną szerokość RAS. Nie ma automatycznej identyfikacji kości.

**Realizacja.** [Walidacja](../application/src/Core/TimingProfile.cs) kompiluje ograniczenia do siedmiu pozycji oraz wyboru zbocza DQ (0/1). Względem RAS↓: zmiana adresu, CAS↓, sample, CAS↑, RAS↑, koniec; dodatkowo wyprzedzenie RAS. Na READ /OE śledzi CAS. Na WRITE DIR=1 i sterowanie FPGA od przyjęcia, aktywacja U3 i /WE trzy takty przed RAS, zwolnienie U3 przy RAS↑, /WE i DQ przed przygotowaniem kolejnego adresu. Żadna operacja nie zmienia DIR przy aktywnym translatorze. RAS-only nie aktywuje CAS ani U3. Inicjalizacja stosuje te same czasy RAS i RP.

STANDARD: próbka ≥ max(tRAC, CAS↓+max(tCAC,tOE), COL+tAA) + droga, każda składowa zaokrąglana w górę. Aplikacja uwzględnia limity użytkownika, FPGA wymusza dolne ograniczenia profilu. Rezerwa minimum 42 ns **nie jest pomiarem**. /CAS i /OE pozostają aktywne minimum trzy takty po sample, RAS kolejne trzy. Minimalny czas końca ≥ RAS↑ + ceil(115 ns). EXPERIMENTAL omija sprawdzenie katalogowej chwili dostępu, nie zwalnia z porządku zboczy i izolacji. Ograniczenia: koniec do 240 taktów, lead do 32. W [potoku 2.1](V2_1_ARCHITECTURE.md) tRC jest odstępem RAS przy gotowym deskryptorze; EP−RR obejmuje również lead + ceil(40 ns/T) + 1. Dla retencji i przerw diagram nie jest rejestracją odstępów. [Krok DDR](MEASUREMENT_ACCURACY.md) nie zmienia siatki sterowania.

Przykład autonomiczny 189 MHz: [5,10,40,43,46,69,8,0] = sample 211,64 ns, CAS↑ 227,51 ns, RAS↑ 243,39 ns, koniec 365,08 ns. Osobne profile aplikacji mogą być szybsze. Trigger operacji, RAS, CAS i DATA_SAMPLE wychodzi po **3 taktach PHY** potoku plus droga do pinu. ERROR/FIRST_ERROR dopiero po rozliczeniu, porównaniu w 27 MHz i synchronizacji. Użyć pretriggera i skorygować opóźnienie wg [kalibracji](CALIBRATION.md).
