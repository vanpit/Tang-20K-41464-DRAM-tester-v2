# V2.1.0 — optymalizacja i STA po routingu

GW2A-LV18PG256C8/I7 C, gw2a18c-011, Gowin Education 1.9.11.03. Poniżej wewnętrzna STA, **nie** zamknięcie toru przez PCB. Jednostki ns. [JSON dla końcowego RTL](../fpga20kprimer/reports/release/) zawierają zegary, ścieżki krytyczne, sumy SHA-256 kopii źródeł z podstawionymi parametrami i lokalnych FS. Dla 17 wariantów rodziny release ponownie wygenerowano pakiety z bieżących źródeł: wszystkie skróty plików wejściowych i lokalnych bitstreamów zgodne z raportami. Archiwalne pliki na poziomie reports/*.json dotyczą V2.0.

|MHz / VCO|T kontrola i RC|krok DQ|LUT / FF|BSRAM / DSP|setup WNS / TNS|hold WNS / TNS|pulse slack|ścieżki|naruszenia S/H|wynik|
|---|---:|---:|---:|---:|---:|---:|---:|---:|---:|---|
|189 / 756|5,291|2,646|8011 / 6555|22 / 4,5|+0,241 / 0|+0,199 / 0|+0,882|17782|0/0|PASS, referencja|
|216 / 864|4,630|2,315|7891 / 6546|22 / 4,5|+0,134 / 0|+0,318 / 0|+0,552|17760|0/0|PASS, eksperyment|
|243 / 972|4,115|2,058|8145 / 6555|22 / 4,5|+0,161 / 0|+0,079 / 0|+0,294|17778|0/0|PASS, laboratorium|
|270 / 1080|3,704|1,852 teoretycznie|7815 / 6552|22 / 4,5|−0,254 / −0,276|+0,206 / 0|+0,089|17777|3/0|FAIL / NOT_FOR_HARDWARE|

189 ma największy zapas setup z trzech pełnych wariantów i większe marginesy pulse/hold niż 243. **Do przyszłego pierwszego uruchomienia: release/189, build 210031, konserwatywny harmonogram, bez skracania rezerwy toru.** 216 daje tu nieco krótszy Classic niż 243 przez zaokrąglenia w górę. 243 do prób rozdzielczości dopiero po weryfikacji elektrycznej. Wszystkie FS pozostają eksperymentalne. PASS w JSON odnosi się tylko do raportowanych kontroli STA.

## Eksperyment kontrolowany

Końcowe źródła, te same ograniczenia i fanout 23. W komórkach setup/hold WNS. Brak próby oznaczono kreską. Wybrany wariant ma DDR i TRACE. Przełącznik analizatora w UI wybiera widok, nie usuwa zasobów; do usunięcia służy parametr syntezy.

|katalog / różnica|189|216|243|270|
|---|---:|---:|---:|---:|
|[release-r2](../fpga20kprimer/reports/release-r2/) route 2|0,241/0,201|0,134/0,318|0,161/0,079|−0,254/0,217|
|[release-p2](../fpga20kprimer/reports/release-p2/) place 2|0,241/0,199|—|0,161/0,079|−0,254/0,206|
|[release-iob](../fpga20kprimer/reports/release-iob/) rejestry wyjściowe I/O|0,063/0,080|—|−1,211/0,093|—|
|[release-ddr](../fpga20kprimer/reports/release-ddr/) IDDR bez historii|1,330/0,228|—|0,000/0,318|—|
|[release-sdr](../fpga20kprimer/reports/release-sdr/) SDR bez historii|1,410/0,079|—|−0,891/0,210|—|

Przeniesienie rejestrów do I/O dało 16 zamiast 1 I/O FF, ale aż 92 naruszone końce przy 243. Bez śladu DDR zużywa przy 189 MHz 8165 LUT / 6234 FF, z nim 8011 / 6555: koszt 321 FF i mniejszy zapas setup; liczba LUT nie jest monotoniczna po optymalizacji. Równe 0,000 to granica precyzji raportu, nie dodatni zapas. Nie użyto tego wariantu do twierdzeń o sprawności aplikacji. Zbieżność place 2 nie jest dowodem niezależnych seedów.

**Historia iteracji** (katalogi bez prefiksu release, nie używać ich FS): pipe, potok SDR, 243 +0,013; ddr po dodaniu próbek +0,114. Po odseparowaniu banku wyjściowego launch krytyczna stała się droga limitu −0,489. Zbadano bare/compact, następnie wydzielono rejestr limitu, podniesiono rezerwę refresh; v210 przy 243 −0,242. Po korekcie liczenia odświeżeń v210-final +0,273, dalsze próby v210-p2/r2/iob. Po dodaniu pary znaczników i poprawce nasycania powstał nowy układ połączeń: tylko rodzina release odpowiada obecnemu HDL. Nie przenosimy najlepszego WNS między rewizjami.

## Zegary i pokrycie

- [SDC](../fpga20kprimer/constraints/primer.sdc): clk 37,037 ns, fast pochodny ×M; generator podmienia M zgodnie z PLL. IDIV=1, FB=M, ODIV=4 (dla 108: 8), PFD 27 MHz; zakresy 3–500 i 500–1250 MHz wg DS102 §3.4.7, zob. [źródła](TIMING_ANALYSIS.md). Lokalne UG286 rozdz. 5 i UG289 rozdz. 4, model GW2A prim_sim.v. Wyjścia CLKOUTP z przesunięciem fazowym i CLKOUTD/D3 z podziałem nie dają dodatkowych niezależnych wejść DQ. Nie użyto PLL do wielofazowego fanoutu: kolejne domeny oznaczają kalibrację przesunięć i dodatkowe CDC. ODDR zmieniłby również generację impulsów i relacje DIR/OE; nie wybrano go. Brak zegarów z LUT.
- Cztery IDDR w IOLOGIC potwierdzone w raportach P&R pełnych wariantów, DQ na K15/IOT30[B], J15/IOT24[A], K16/IOT24[B], H14/IOT20[A]. Q0 i Q1 odpowiadają narastającemu i opadającemu zboczu jednego fast. To nie są dwa zegary asynchroniczne. Rzeczywisty współczynnik wypełnienia, jitter i rozrzut wejść wymagają pomiaru. STA nie dowodzi stałego półokresu na podstawce.
- Nie rozcięto clk↔fast. 189 krytyczne retired→return_retired R→F, relacja 2,645 ns, skew −0,003 ns. 216/243 krytyczne release_fast→reset śladu R→R, skew 0,000 ns. 270 request_bank→sync_0 clk→fast, skew +2,088 ns; 2 naruszone końce między domenami widoczne w tabeli. Fmax samej domeny nie wystarcza. Krytyczne hold: odpowiednio zapis FIFO, potok triggera, zapis FIFO, zapis FIFO; skew 0,000 ns.
- Globalne TNS w tabeli to suma najgorszych naruszeń na endpoint, **nie** suma TNS domen (ta ostatnia przy 270 wynosi tylko −0,011). Przy niepełnym wykazie 25 ścieżek pole endpoint_tns pozostaje null. Liczba pokazanych naruszeń CDC jest dolnym ograniczeniem. Recovery/removal: brak użytecznej tabeli, nie zero naruszeń. LOCK asynchronicznie odcina, każda domena zwalnia reset przez własne cztery FF. Przebiegi wymuszone w symulacji nie mierzą metastabilności.
- **Unconstrained: liczba nieznana**. Z raportu nie można wyliczyć kompletnej listy. UART RX i przycisk są asynchroniczne do pierwszych FF; LOCK i wejścia resetu, tor DQ względem RAS/CAS, zewnętrzne opóźnienia sterowania, U3, zasilanie, LED, trigger i UART TX nie mają dowiedzionych czasów względem zewnętrznego odbiornika. Celowo bez false paths, multicycle i asynchronous groups. Po kalibracji można ograniczyć odcinki pin–FF i FF–pin oraz podać osobne minima/maksima wejścia dla obu zboczy. Jeden wirtualny zegar nie odwzoruje jednocześnie zależności RAS, CAS, adresu, OE, kierunku i zmiennej pozycji próbki. [Budżet i plan pomiarów](MEASUREMENT_ACCURACY.md).

Odtworzenie: `python fpga20kprimer/scripts/experiment.py nowa-etykieta 189 216 243 270`. Dodatkowe opcje: `--route 2`, `--place 2`, `--iob 1`, `--trace 0`, `--trace 0 --ddr 0`. Osobne katalogi, bez programatora; błąd dowolnego wariantu zwraca niezerowy kod po zapisaniu raportów.
