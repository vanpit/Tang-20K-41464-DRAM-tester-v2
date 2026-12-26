# Primer 20K — wyniki implementacji i wybór zegara

**Aktualizacja:** [STA 2.1](V2_1_TIMING_OPTIMIZATION.md): wewnętrznie zamknięte do 243 MHz. Pliki full-*.txt dotyczą teraz 2.1; wyniki 2.0 dostępne w ebcbaea.

## Archiwum 2.0 — poniższe wyniki i ograniczenia dotyczą tylko starej rewizji

**Wariant podstawowy: 189 MHz (5,291 ns).** Najszybszy wariant bez naruszeń
wewnętrznej STA: **216 MHz (4,630 ns)**, doświadczalny. Przy domyślnych
opóźnieniach oba wykonują pełny Classic w tym samym czasie; 189 MHz daje
o 0,231 ns (37%) większy zapas setup, odpowiada profilom referencyjnym
i V1. Do porównań rozdzielczości można użyć 216 MHz po przeliczeniu
wszystkich taktów z MHz zwróconych przez HELLO. Nie używać 243 i 270 MHz
na sprzęcie. Brak pomiarów fizycznych.

## Zegary i sposób analizy

Gowin Education V1.9.11.03, GW2A-LV18PG256C8/I7, wersja C, narożniki
Slow 0,95 V 85°C (setup) i Fast 1,05 V 0°C (hold). Wejście H11 27 MHz,
dedykowany rPLL, IDIV_SEL=0 (dzielnik 1), FBDIV_SEL=M−1, ODIV_SEL=4
(z wyjątkiem 108 MHz: 8). Fout = Fin × M; VCO = Fout × ODIV.
Dla C8/I7 zakres wejścia i PFD 3…500 MHz, VCO 500…1250 MHz;
27 MHz PFD i wszystkie warianty w tabeli mieszczą się w tych przedziałach.
Źródło: [Gowin DS102-2.7.6E, §3.4.7](https://www.gowinsemi.com/upload/database_doc/1830/document/6831328fb9769.pdf#page=47)
i UG286-1.9.9E, rozdział o PLL/rPLL w lokalnym IDE/doc/EN.

[SDC](../fpga20kprimer/constraints/primer.sdc) definiuje zegar bazowy oraz
create_generated_clock na sieci fast. Oba ograniczenia mają w raporcie
status Actived. Częstotliwości żądane = wyliczone z parametrów IP = wykazane
w Clock Summary z dokładnością tabeli. Nie użyto set_clock_groups,
false path ani multicycle. Dla nieużywanych CLKOUTP/D/D3 narzędzie raportuje
brak ścieżek do wyznaczenia Fmax. To nie jest brak ograniczeń dla fast.
Wariant 189 MHz: 13 721 analizowanych ścieżek, 12 954 punkty końcowe,
w tym 5 na zboczu opadającym. Narzędzie nie podaje sumy nieograniczonych
ścieżek (w JSON null, **nie zero**). Nie ma w SDC czasów wejścia i wyjścia
względem podstawki. Asynchroniczne RX i T2 korzystają z synchronizatorów.
Recovery/removal w finalnej implementacji: „Nothing to report”; nie zastępować
braku wyniku liczbą ani nie utożsamiać go z próbą utraty LOCK.

## Po implementacji

Wszystkie liczby slack/TNS w ns. LUT oznacza same LUT, bez ALU. FF zawiera I/O.
Dla wszystkich wariantów: 22/46 BSRAM, 2,5/24 DSP, 0 naruszeń hold, hold TNS 0.
Każdy wiersz odsyła do raportu wraz ze ścieżkami krytycznymi, hashami źródeł i .fs.

|MHz|M|VCO MHz|Krok ns|LUT|FF|Setup WNS|Hold min|Setup TNS|Błędne końce setup|Min. zapas impulsu|
|---:|---:|---:|---:|---:|---:|---:|---:|---:|---:|---:|
|[108](../fpga20kprimer/reports/108.json)|4|864|9,259|6598|5167|5,098|0,318|0|0|2,867|
|[135](../fpga20kprimer/reports/135.json)|5|540|7,407|6569|5173|3,141|0,201|0|0|1,941|
|[162](../fpga20kprimer/reports/162.json)|6|648|6,173|6599|5170|2,002|0,077|0|0|1,323|
|[189](../fpga20kprimer/reports/189.json)|7|756|5,291|6572|5173|0,859|0,211|0|0|0,882|
|[216](../fpga20kprimer/reports/216.json)|8|864|4,630|6614|5164|0,628|0,229|0|0|0,552|
|[243](../fpga20kprimer/reports/243.json)|9|972|4,115|6694|5173|−0,696|0,229|−2,345|4|0,294|
|[270](../fpga20kprimer/reports/270.json)|10|1080|3,704|6564|5170|−0,541|0,217|−1,738|8|0,089|

Uwaga: per-clock TNS w sekcji 2.4 Gowin nie uwzględnia tu naruszeń
między zegarami! W tabeli podano sumę najgorszych ujemnych slacków na
unikalny punkt końcowy z sekcji 3.1.1, po sprawdzeniu kompletu 4/4 i 8/8
względem sekcji 2.1. Parser zwraca null, jeśli nie ma kompletu.
Przy 189 MHz wewnętrzne oszacowania Fmax dla clk i fast wynoszą odpowiednio
52,111 i 255,368 MHz, lecz krytyczna jest ścieżka **pomiędzy** zegarami:
core/tx_data_2 → core/bus/b1_4, data delay 2,274 ns, skew 2,088 ns.
Najgorsze hold: wskaźnik odczytu nadajnika do RAM pakietu.
Przy 243 i 270 MHz blokuje transfer do PHY, mimo dobrego Fmax samej domeny.
To powód, by nie traktować tabeli Fmax jako wyniku zamknięcia timingów.

189 MHz: logika 7773/20736, brak latch, 5168 FF logiki i 5 I/O, 29 linii
I/O. Synteza przed P&R podaje 6590 LUT i przypisuje 21 BSRAM do stats
(mapa i FIFO) oraz 1 do nadajnika. P&R: 17 SDPB i 5 SDPX9B. Sama mapa 65536×4
wymaga 16 bloków w organizacji 16 Kib użytecznych; nie została rozwinięta
do FF. Ostrzeżenia EX3791 dotyczą obcięcia wyniku inkrementacji algorytmu
i wiersza do 8 bitów oraz odejmowania i dodawania MULT w 17-bitowym
akumulatorze refresh. Ostatni wiersz przechodzi jawnie do 0, następny
algorytm ma ograniczony zakres, a w budżecie bit 16 wykrywa pożyczkę.

## Optymalizacja i odtwarzanie

[Wersja wyjściowa](../fpga20kprimer/reports/189-baseline.json) nie przeszła:
WNS −4,776, hold −0,883, recovery −0,440. Rejestracja zdarzeń i dekodowania
triggera oraz próbka powrotna na opadającym zboczu fast poprawiły
[wynik](../fpga20kprimer/reports/189-pipelined-trigger.json) do −0,906
i +0,225. Rejestrowanie zdarzeń harmonogramu takt wcześniej oraz stabilizacja
pól konfiguracji dały [kolejną iterację](../fpga20kprimer/reports/189-schedule.json)
z +0,082 setup. Zmiany triggera i LED zmieniły rozmieszczenie.

[Dla wcześniejszej rewizji](../fpga20kprimer/reports/189-prior.json),
przed podwójnym buforowaniem konfiguracji, sprawdzono
[16 wariantów algorytmów implementacji](../fpga20kprimer/reports/189-prior-routes.json).
Przy włączonym umieszczaniu rejestrów wyjściowych w IOB najlepsze setup
wyniosło +0,133 (place 1, route 2), zmiana maxfan 23→12 lub 40 nie pomogła.
Place 3 i 4 są w SUG100-4.4.2E, ale lokalna wersja odrzuca je komunikatem
„unknown place option value”. Place 1, route 1, maxfan 23 i oreg_in_iob 0
dały +0,915. **To nie jest wynik finalnego RTL**. Na tych ustawieniach
ponownie zbudowano całą macierz po poprawce atomowego zatwierdzania.
Powtórne kompilacje w osobnych katalogach odtworzyły minima setup i hold.
Nową próbę na aktualnych źródłach uruchamia
`python fpga20kprimer/scripts/routes.py --mhz 189 --jobs 3`; niezależne
katalogi nie nadpisują głównego bitstreamu.

Skutkiem rezygnacji z automatycznego pakowania wyjściowych FF do IOB jest
konieczność szczególnej weryfikacji różnic opóźnień na pinach. W szczególności
trzeba zmierzyć RAS, CAS, OE, WE, DIR, adresy i DQ na rzeczywistej płytce,
nie tylko odstęp pomiędzy zboczami w RTL. 2–3 ns nie osiągnięto.
DDR, dodatkowe fazy PLL lub przesunięcie zegara próbki wymagają osobnego
projektu PHY i STA obu zboczy oraz kalibracji, nie wynikają automatycznie z
możliwości rPLL. Nie zastosowano zegarów z LUT ani łańcuchów opóźniających.

## Czas pracy: odrębna symulacja funkcjonalna, nie pomiar sprzętu

[Verilator](../fpga20kprimer/sim/full.cpp), 65 536 adresów, Classic bez przerwy,
domyślny harmonogram dla klasy 150 ns, 655 360 odczytów i 720 896 zapisów.
Operacja to odstęp pierwszych dwóch CAS↓, bez narzutu okresowego refresh;
czas całkowity zawiera start, inicjalizację, refresh i zamknięcie.
Model dwustanowy nie weryfikuje opóźnień ani Hi-Z. Wynik symulacji
funkcjonalnej dla 243/270 **nie unieważnia** błędów STA.

|MHz|Operacja ns|Cały zestaw ms|Refresh|Najdłuższy odstęp RAS wiersza µs|
|---:|---:|---:|---:|---:|
|[108](../fpga20kprimer/reports/full-108.txt)|666,667|962,934|72013|3413,704|
|[135](../fpga20kprimer/reports/full-135.txt), [162](../fpga20kprimer/reports/full-162.txt)|629,630|907,337|67843|3413,852|
|[189](../fpga20kprimer/reports/full-189.txt), [216](../fpga20kprimer/reports/full-216.txt), [243](../fpga20kprimer/reports/full-243.txt), [270](../fpga20kprimer/reports/full-270.txt)|592,593|851,313|63641|3413,333|

Wąskim gardłem pozostaje skok 37,037 ns w sterowniku przy handshake.
W niezależnym teście pinowym Icarus z DTP i modelem podstawki średnia
z 335 odstępów CAS (włącznie z refresh) wyniosła 615,833 ns przy 189 MHz
oraz 615,815 ns przy 216 MHz. Użyto 16 adresów, 336 operacji; wyniki nie
są liczbami z pełnego Verilatora. Oba testy wykazały prawidłowy pojedynczy
przebieg mimo powtórzenia START po zakończeniu testu.
