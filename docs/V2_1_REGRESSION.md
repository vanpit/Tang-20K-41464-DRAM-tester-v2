# Regresja 2.1.0 — 26.12.2026, wyłącznie offline

Wyniki poniżej pochodzą z oddzielnych uruchomień testów. [Punkt odniesienia A](V2_0_1_AUDIT_FIXES.md), [pełne pomiary cyfrowe](V2_1_BENCHMARKS.md), [STA](V2_1_TIMING_OPTIMIZATION.md). Nie uruchamiano transportu fizycznego ani programatora.

|Zakres|Dowód i wynik|
|---|---|
|.NET 10 Release|72/72, w tym wykrycie niepełnego PASS, obcego ID monitora, stanów STRESS/RET/LAB, mieszanych i niepełnych powtórzeń, half-tick 189–270, dekodowanie próbki i historia.|
|DEMO ↔ RTL|Nowy tryb vectors mostka C#: 36 par CONFIG/TIMINGS przekazanych do rzeczywistych rejestrów i sekwencera, 4800 operacji zgodnych pojedynczo (przebieg, ID, faza, suboperacja, adres, W/R, dane, kierunek). Wszystkie 18 ID, dwa przebiegi, zakres 00FD–0102 lub kolumna 97 w FC–FF, odwrócenie poza retencją, PRBS B731, maska B, cztery klasy. To osobny test, bez serializacji UART.|
|Icarus, sekwencer|18 ID, w tym wszystkie March, pełny Classic 1376256 operacji i permutacja XOR, osobno 65536 powtórzeń jednego adresu.|
|Icarus, kontroler i DRAM|38 przypadków, 10849 próbek. Błędy, nieodpowiadający DUT, X/Z i dane późne bez STOP od testbencha, maskowanie DQ, 256 błędów / 224 drops, zatrzymanie przed W1 po R0, STOP na R i W, reset w CAS, pauza z refresh, 4 ms bez refresh, praca ręczna i ciągła.|
|Dodatkowe +matrix i +drain|Częściowe wiersze, kolumna, FFFF, wielokrotne błędy: 40 dla jednego adresu, 32 rekordy i 8 drops, sprawdzony ostatni rekord. Wymuszone spóźnienie → FAULT. Przy 53 T pauzy podczas R/W/REF, STOP z oczekującym i aktywnym dostępem: 120 R/120 W, brak błędów; limit 2 w March: dokładnie 2 R i 9 W.|
|[Checker](../fpga20kprimer/sim/edges_tb.sv)|176 RAS, EP 67–77, niezależny licznik zboczy, precharge, CAS i RAS, celowa zmiana DQ pomiędzy zboczami (5→A), kontrola wyniku i surowych próbek 10 i 11. Bezpośrednie wstrzyknięcie nielegalnego EP=67 z pominięciem walidatora: wykryto wszystkie 15 krótkich RP.|
|[Statystyki](../fpga20kprimer/sim/stats_tb.sv)|Równoległy lookup i RMW, OR kolejnych masek, unique, przepełnienie FIFO i kasowanie, wymuszenie granic 64-bitowych. Naprawiono przedwczesne nasycenie: MAX−3 + 1 = MAX−2, dopiero dodanie 4 daje MAX.|
|[PLL](../fpga20kprimer/sim/pll_tb.sv)|Cold boot bez strat, 8 wymuszonych zaników po LOCK: IDLE, inicjalizacja, READ, WRITE, REFRESH, PAUSED, retencja, TX UART. Izolacja i brak zielonej LED po utracie, FAULT po odzyskaniu, poprawna historia, brak wznowienia.|
|UART|17 odpowiedzi/zdarzeń, CRC, COBS, STOP bit, timeout, glitch, retransmisja. DIV 234 i 1641. W osobnej próbie powtórzenie każdej z 11 mutacji przez UART do liczącego stubu wykonało się tylko raz, w tym przy 65535→0. Stary token i poprzedni właściciel odrzucone, kolejna sesja otrzymała nowy Run ID. Przyspieszony DIV=12: 32/32 maksymalnych PING po 64 B przy jednym oczekującym. Celowe złamanie kontraktu bez oczekiwania: tylko 22/32, dokładnie 10 framing_errors, brak uszkodzonych odpowiedzi i poprawny następny PING. Brak odbiorcy nie blokuje wykonywania testów.|
|C# → UART top → model → C#|189/216/243 MHz, DIV=234, po 8 odpowiedzi i 5 zdarzeń. START powtórzony po zakończeniu bez ponownego wykonania; Run ID=1, 160 R/176 W, PASS, wyłączenie, LED, monitor i ślad; średnio 374,958 / 370,842 / 371,940 ns między CAS z refresh. Osobno 5 wymian kodera z RTL.|
|Verilator|Classic 65536 słów, 108/135/162/189/216/243/270 MHz: odpowiednio 554,078074 / 548,669593 / 536,066000 / 519,371148 / 513,600074 / 515,095963 / 505,525926 ms. Max aktywacji tego samego wiersza w RUN ≤3413,667 µs. 24 pełne testy przy 189: 48 operacji wstępnych, min/max/suma/liczba par RAS monitora zgodne z niezależnym licznikiem. 270 przechodzi funkcjonalnie, ale **nie STA**.|
|Lint|Verilator --lint-only --top-module controller -Wno-fatal, kod 0; pozostały ostrzeżenia szerokości (rozszerzenia liczników i sumy, logiczne ! wektorów, operacje na budżecie). To nie jest lint bez ostrzeżeń.|
|Publikacja win-x64|Self-contained 2.1.0, DEMO --verify-ui --audit-layout: 11914 sprawdzenia, 0 błędów. 6 kart, 1440×900 i 1920×1080 przy 96 DPI, 1280×800/120, 1440×900/144, 1280×700/192. Zapisano także pięć sekwencji RR/WW/RW/WR/R–REF–R. Kontrole położenia analizatora i monitora, jednostki sweep, stabilność, siatki, przyciski i kolumny. Obejrzano zrzuty, zwiększono miejsce na podsumowanie i szczegóły. [Instrukcja](Instrukcja.html) zawiera zrzuty z DEMO.|

## Odtworzenie

- `python tools/test.py` — zestaw podstawowy, wektory, kontroler, +matrix, +drain, PLL, integracja 189 i .NET. `python fpga20kprimer/sim/dtp_test.py --top 216` oraz analogicznie 243. Do wersji szybkiej służy --quick. Pełny zakres w tym badaniu sprawdzano Verilatorem, a nie opcjonalnym wielogodzinnym +full Icarus.
- `python fpga20kprimer/sim/full.py 108 135 162 189 216 243 270` bez BENCH. Zmienna BENCH tylko dla 189; [interpretacja i konfiguracja](V2_1_BENCHMARKS.md).
- [Publikacja](../README.md), następnie uruchomienie lokalnego DramTester.exe wyłącznie z `--demo --verify-ui --audit-layout`. Zrzuty i check.log trafiają do verification obok programu.

## Co pozostaje otwarte

Symulacja Icarus jest czterostanowa z modelem opóźnień pamięci, Verilator dwustanowy. Modele IDDR odwzorowują kolejność i latencję, nie metastabilność. Lokalny pakiet ma prim_tsim.v, lecz wygenerowana netlista .vg jest chroniona pragma protect, brak odpowiedniego SDF i zgodnej ścieżki symulacji czasowej Icarus. **Nie wykonano symulacji z opóźnieniami po P&R.** Nie ma dowodu formalnego wszystkich kombinacji pauz, reconnect, konfiguracji i faz zegarów; dodatkowe warianty bez TRACE, z I/O FF i SDR służyły do porównań P&R, nie przeszły całej macierzy top. DEMO syntetyzuje ślad i statystyki czasu, nie modeluje fizycznego toru. [Kwalifikacja elektryczna](MEASUREMENT_ACCURACY.md) pozostaje do wykonania.
