# V2.0.1 — dziennik audytu

Baza ebcbaea, czysty main. Przed edycją tools/test.py PASS, 59/59 .NET, 27 przypadków Icarus, 9930 próbek, top 189/216 MHz 6 odpowiedzi i 5 zdarzeń. Pełny Verilator 189/216: 720896 W + 655360 R, 63641 refresh, 3413,333 µs, 592,593 ns, 851,313444 ms. SHA-256 źródeł build i FS zgodne z JSON 189/216/243/270. Logi lokalne build/base*.log. Bez sprzętu.

|Problem i skutek|Zmiana i dowód offline|Granica|
|---|---|---|
|A1 X/Z nie inkrementował errors, stała F pasowała do All ones|phy: tylko w symulacji zamiana nieznanej próbki na komplement, niezależny monitor controller_tb. controller: przed testem 6 grup po 4 W i 4 R (0000,00FF,FF00,FFFF), 0/F/5/A/3/C XOR maska pozycji. Testy 13,15–19 bez STOP, także kontynuacja przy zerze błędów algorytmu.|Destrukcyjne także poza zakresem. Tylko wybrane DQ. Stała, alias i brak odpowiedzi nie identyfikują jednoznacznie uszkodzenia. Przy pominięciu brak zielonej LED.|
|A2 stałe LOCK ukrywało awarię|controller: !rst z synchronicznego zwalniania LOCK, nadzór 27 MHz poza resetem PHY, nasycenie i przerwanie. Test utraty podczas aktywności sprawdza FAULT i izolację.|Historia do rekonfiguracji, nie do utraty zasilania; podczas resetu brak DTP.|
|A3 mapa dopiero na końcu|Coverage.cs odtwarza zatwierdzony prefiks wg obu liczników i Simulation.Plan. AuditTests: XOR w obie strony i częściowy March. Rozłączne Written/Verified/Completed, maska ma priorytet.|Mapa błędów krocząca podczas pracy. Prostokąt PC: odrębne Run ID, po rozłączeniu nie odtwarza całej serii.|
|A4 FIFO nie dowodzi pojedynczego wystąpienia|MemoryMap: po drops wyłącznie dolna granica. RMW i nasycane statystyki niezależne, bez nowej BSRAM; controller_tb sprawdza 256 błędów, 224 drops, 1024 bity.|Pełne OR dopiero po odczycie 512 bloków i sprawdzeniu ID; nie jest licznikiem.|
|A5 pozorna dokładność i stary PASS|Sweeps, SweepPage, HistoryStore: prekompilacja, deduplikacja CONFIG+TIMINGS+MHz, próby, osobne Y, recheck, mieszany MARGINAL. AuditTests 100–105 ns → 19/20, retencja całe ms.|Krok to rozdzielczość cyfrowa; niepewność analogowa nieznana.|
|A6 mylenie końca z tRC|TimingPage: koniec PHY i RP min. full.cpp mierzy RAS i RP na wyjściach: domyślnie 112−69=43 dodatkowe takty, 227,51 ns.|Narzut zależy od fazy zegarów i refresh.|
|A7 kolizja seq|dtp, Tester, DemoLink: OPEN, monotoniczny token i echo. Ten sam START po zakończeniu: jedna realizacja, 7 odpowiedzi w top. AuditTests: zmiana właściciela, reset, ponowienie.|Starszy tryb bez koperty nie zapewnia tej ochrony. Nie ma nieulotnego identyfikatora restartu.|
|A8 licznik refresh nie mierzy wiersza|full.cpp: wszystkie RAS w RUN, 24 pełne testy w v201-bench.txt. controller_tb: retencja, pauza, tryb ręczny i przerwa.|Nie obejmuje wszystkich konfiguracji użytkownika.|
|A9 niepełny PASS|Tester wymaga dokładnej liczby R i W, końca, przebiegu, PLL, odłączenia, poprawnej odpowiedzi DUT lub jawnego LAB. AuditTests odrzuca złą proporcję R/W.|Brak dowodu formalnego wszystkich sekwencji.|

Release 2.0.1: 64/64 .NET. DEMO 10319 asercji geometrii bez błędu. Pierwsze STA 216 −0,049 ns, route 2 −0,671 ns. Po poprawce maskowania ręcznego odczytu (starsze bity to kursor!) ponowny P&R [189](../fpga20kprimer/reports/v201-final/189.json) +1,267/+0,217 ns i [216](../fpga20kprimer/reports/v201-final/216.json) +0,391/+0,317 ns. Verilator Classic 851,340148 ms przy obu zegarach; liczby R/W i refresh bez zmian. Różnica 26,704 µs obejmuje 48 operacji wstępnych; przy krótkiej stabilizacji mogą się ukryć pod czyszczeniem mapy.

Końcowa regresja A: Icarus 37 przypadków / 10752 próbki, UART 17 odpowiedzi i zdarzeń, top 189/216 PASS.
