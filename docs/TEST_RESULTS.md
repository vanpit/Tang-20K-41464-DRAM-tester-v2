# Weryfikacja offline — 26.12.2026

## Aplikacja 2.2.0 / firmware 2.1.0

- Release .NET 10 x64: **93/93**. [Próby asystenta](../application/tests/AssistantTests.cs): plany 162/189/216/243 z DDR i bez, sekwencje, pauza i STOP podczas pracy, anulowanie między etapami, rozłączenie, PLL, kompletność, DQ i rozkłady, alias, retencja, granice i niemonotoniczność, 65 280 × 4, obliczenia profilu, treści i odnośniki, eksport, odczyt SQLite, transport testowy DTP bez kanału bocznego.
- Samodzielna publikacja Windows: `dotnet publish application/src/App/App.csproj -c Release -r win-x64 --self-contained true -o application/publish/win-x64`. Próba `DramTester.exe --demo --verify-ui --audit-layout` zakończona kodem 0: **19 447 kontroli, 0 błędów**, 59,92 s z generowaniem zrzutów. 100/125/150/200%, pięć kombinacji rozmiaru i skali, siedem kart, także plan, raport, pomoc i lekcja. WM_DPICHANGED tylko dla okna weryfikacji. Nie sprawdzano fizycznego przenoszenia między monitorami. Liczba sprawdzeń zależy od danych na liście.
- DEMO: wszystkie sześć procedur, w tym dogęszczanie i Sample × tRCD, zrzuty, odtworzenie i eksport raportu. [Instrukcja](Instrukcja.html#asystent) zawiera 17 nowych ujęć. Nie wykonano wielogodzinnej próby obciążeniowej.
- Icarus: `python tools/test.py --rtl-only` PASS, m.in. 38 przypadków kontrolera, 10 849 próbek, macierz retencji, opróżnianie potoku, PLL, UART. Nie uruchamiano programatora. Odczytano [istniejące raporty P&R](../fpga20kprimer/reports/release/) bez ponownej syntezy: WNS setup/hold 189 MHz +0,241/+0,199 ns, 216 +0,134/+0,318, 243 +0,161/+0,079; 270 −0,254/+0,206, trzy naruszenia setup. Wewnętrzna STA nie kwalifikuje podstawki.
- **Brak pomiarów fizycznych**. Nie otwierano COM, nie zasilano DUT, nie programowano FPGA.

## Wcześniejsza weryfikacja

**Aktualizacja:** [Regresja 2.1](V2_1_REGRESSION.md) i [wyniki A](V2_0_1_AUDIT_FIXES.md). Testy X/Z nie wymuszają już STOP; istnieje kontrola odpowiedzi DUT i cyfrowe próbkowanie DDR.

## Archiwum 2.0 — poniższe wyniki i ograniczenia dotyczą tylko starej rewizji

Windows x64, Icarus 14.0 devel, Verilator 5.055 devel, .NET SDK 10.0.404, Gowin Education 1.9.11.03. Bez programowania, otwarcia COM, resetu ani testów fizycznych. Nie utożsamiać stanu symulatora z pomiarem.

| Zakres | Wynik |
|---|---|
| Oryginalny Primer V1 | 2 stanowiska RTL: cztery profile próbkowane za późno i pełny zapis MATS bez refresh; [szczegóły](V1_AUDIT.md). |
| Sekwencer V2 | 19 przypadków: wszystkie ID 0…17 i test granicy 65536 przebiegów na jednym słowie. Classic 1 376 256 operacji, wszystkie adresy XOR porównane z iloczynem i sprawdzone pod kątem duplikatów. |
| Kontroler z modelem 4-stanowym | 27 przypadków, 9930 chwil próbki, w tym 4 nominalne czasy dostępu na krótkim zakresie z różnymi taktami próbki, stuck-at 0/1, 0000, FFFF, wiersz, kolumna, alias, transition, coupling, DQ2, retencja, masowe błędy i przepełnienie, limit 1, STOP w obu kierunkach, pauza z refresh, PLL i restart, brak kości i za późne dane, sesja ręczna, praca ciągła, przerwa 4 ms. Przy 256 błędach: 32 szczegóły, 224 odrzucone, 1024 błędne bity, 256 adresów, FAIL. |
| Bank DTP | 1 zestaw asercji: niepełna konfiguracja nie trafia do T2, wyścig SET/START, zła długość, okno refresh, blokady, LED, kolejność półbajtów w bitmapie. Łącznie 47 przypadków rdzenia (19+27+1), bez sztucznego sumowania każdej asercji. |
| DTP | 7 wspólnych wektorów, 17 sprawdzonych odpowiedzi/zdarzeń, próby DIV=234 i 1641. 5 wymian C# → RTL UART → C# ze skróconym odbiorcą poleceń. |
| Pełny top | C# → UART DIV=234 → top → model podstawki przy 189 i 216 MHz. Po 6 odpowiedzi, 5 zdarzeń, 336 operacji Classic na 16 adresach. Ponowiony START po zakończeniu bez ponownego wykonania. PLL w symulacji jest modelem zegara. |
| Verilator — cały Classic | 7 częstotliwości × 65536 adresów. 720896 zapisów, 655360 odczytów, PASS, zasilanie wyłączone. [Raporty](TIMING_ANALYSIS.md). Dla 189 MHz 851,313 ms, maks. przerwa wiersza 3413,333 µs. Pełny test Icarus wcześniejszej wersji PHY z interwałem 2500 i ep=66: 851,362 ms, 64177 refresh. Nie jest to pełny test czterostanowy końcowego bitstreamu. |
| .NET / DEMO | 59/59, bez pominięć. 14 scenariuszy, history/eksport, ramki, pętla bajtowa, cała mapa, wznowienie komunikacji. [Próba realnego okna](APPLICATION.md): 6 kart, 9 stanów, 20 renderów, 108 punktów serii, kod wyjścia 0. |
| Cel JTAG | 1 pozytywny i 5 odrzuconych przypadków wyłącznie na danych fikcyjnych. |

**Porównanie czasu:** V1 w symulacji 80 ns: 26,704871 ms między pierwszym zapisem MATS i pierwszym odczytem, średnio ok. 407,5 ns/operację. V2 na konserwatywnym 150 ns: 592,6 ns między pierwszymi CAS, ok. 618,6 ns/operację licząc cały Classic z rozruchem i refresh. To nie jest porównanie jednakowych profili ani deklaracja przyspieszenia. V2 poświęca przepustowość na izolację, zapas próbki, pełny cykl, odświeżanie i handshake. Wyższy zegar nie usuwa kwantyzacji decyzji co 37,037 ns.

## Odtwarzanie

- `python tools/test.py --quick` — bank rejestrów, sekwencer, UART, most .NET, testy .NET. Dodaj `--audit` do odczytu sąsiedniego V1. `python tools/target_check.py` — dry-run.
- `python tools/test.py` — również model i top przy 189 MHz. `python fpga20kprimer/sim/dtp_test.py --top 216` — drugi wariant. `--rtl-only` w tools/test.py pomija .NET. Przebiegi w lokalnym build/cycles.vcd, ograniczony fragment z odczytem i zapisem. `python tools/test.py --full` dodaje kosztowny pełny Icarus.
- Verilator: jeżeli brak lokalnego Zig, `python -m pip install --target build/compiler ziglang==0.14.1` (bez globalnej instalacji), następnie `python fpga20kprimer/sim/full.py 189 216 108 135 162 243 270`. Funkcjonalny scoreboard na zboczach CAS i RAS, osobny od modelu opóźnień. Raporty full-*.txt.
- [Macierz Gowin i pliki lokalne](FPGA_BUILD.md). [Test GUI](APPLICATION.md).

## Granice wnioskowania

Model Icarus stosuje uproszczone opóźnienia i wybrane kontrole setup/hold; nie modeluje elektryki, temperatury, wszystkich parametrów producenta ani metastabilności. Przy celowym X/Z monitor wykrywa niepoprawną próbkę i testbench wymusza STOP; rzeczywisty FPGA nie rozpoznaje symbolu Z ani nie ma detektora obecności. Nie traktować pustej podstawki jako testu PASS. Liczniki i OR nie oznaczają pełnej historii każdej komórki. Czas względem wiersza wyznaczono w symulacji, nie jest sprzętowym odczytem z licznika czasu na pinie. Tryb CBR, podziałki 2–3 ns, szybsze UART i certyfikacja katalogowa nie są dostępne. Zewnętrzny budżet I/O i zachowanie w czasie konfiguracji wymagają [pomiaru](HARDWARE_VALIDATION_PLAN.md).
