# 41464 DRAM Tester • aplikacja 2.2.0 / firmware 2.1.0

**Diagnostic Assistant & Interactive Help** — sześć lokalnych procedur, objaśnienia F1, lekcja DRAM i porównanie raportów. Start w DEMO: [ilustrowana instrukcja](docs/Instrukcja.html#asystent). [Asystent](docs/DIAGNOSTIC_ASSISTANT.md) · [reguły](docs/DIAGNOSTIC_RULES.md) · [pomoc](docs/CONTEXT_HELP.md) · [interpretacja](docs/INTERPRETING_RESULTS.md). Nie zmieniono RTL ani DTP. Wersja sprawdzona offline, bez pomiarów sprzętowych.

**Stan offline:** [poprawki audytu V2.0.1](docs/V2_0_1_AUDIT_FIXES.md) → [potok i analizator DQ](docs/V2_1_ARCHITECTURE.md). W symulacji autonomicznego Classic przy 189 MHz czas spadł z 851,313 do 519,371 ms. [Benchmark czterech klas](docs/V2_1_BENCHMARKS.md) · [regresja](docs/V2_1_REGRESSION.md) · [raporty P&R](docs/V2_1_TIMING_OPTIMIZATION.md) · [dokładność](docs/MEASUREMENT_ACCURACY.md).

Wewnętrzna STA: 189 MHz referencyjny, 216 i 243 MHz badawcze, 270 MHz odrzucony. Krok DDR 2,646 ns przy 189 MHz nie oznacza takiej dokładności na podstawce. Domyślna kontrola DUT jest destrukcyjna również poza wybranym zakresem. Aplikacja wymaga DTP 1.1 lub nowszego, nowe funkcje DTP 1.2.

**Pierwszy raz z testerem?** Otwórz [ilustrowaną instrukcję krok po kroku](docs/Instrukcja.html) w przeglądarce. Działa bez internetu. Rozdziały 1–4 pokazują pierwsze ćwiczenia w DEMO, a 7–8 połączenie z płytką i test kości.

Lokalny tester 65536 × 4 dla Tang Primer 20K, Lite Dock, PCB 1.1, ZIF DIP18. Wariant referencyjny: **189 MHz**. [Wyniki offline](docs/TEST_RESULTS.md) i [stan implementacji](docs/IMPLEMENTATION_STATUS.md). Nie wykonano testów fizycznych. Dostępy do pamięci są destrukcyjne.

## Uruchomienie bez sprzętu

PowerShell z katalogu projektu. Gotową publikację można uruchomić pierwszym poleceniem; reszta służy do odtworzenia kompilacji i testów.

```powershell
& '.\application\publish\win-x64\DramTester.exe' --demo
dotnet publish application/src/App/App.csproj -c Release -r win-x64 --self-contained true -o application/publish/win-x64
python tools/test.py --quick
python tools/test.py
python fpga20kprimer/scripts/experiment.py lokalna-proba 189
```

Wymagania do budowy: .NET 10 SDK, Python 3.10+, OSS CAD Suite z Icarus, Gowin Education. Aplikacja self-contained nie wymaga SDK. W DEMO wybierz kafelek, scenariusz i ROZPOCZNIJ DIAGNOSTYKĘ albo przejdź do TEST → START. Bez tej flagi aplikacja nie otwiera automatycznie COM. VS Code: [zadania](.vscode/tasks.json) nie uruchamiają programatora. Kompilacja nie zmienia sprzętu. Pliki binarne i wydruki robocze pozostają lokalne poza Git.

## Dokumentacja

- [Audyt V1](docs/V1_AUDIT.md) · [Płytka, ryzyko VOH/VIH](docs/HARDWARE.md) · [Piny](hardware/PCB-1.1.md)
- [Architektura](docs/ARCHITECTURE.md) · [Algorytmy](docs/TEST_ALGORITHMS.md) · [Retencja](docs/RETENTION.md)
- [Gowin](fpga20kprimer/PrimerV2.gprj) · [Budowanie](docs/FPGA_BUILD.md) · [Analiza STA](docs/TIMING_ANALYSIS.md)
- [Timingi DRAM](docs/DRAM_TIMINGS.md) · [Profile](profiles) · [Kalibracja](docs/CALIBRATION.md)
- [Aplikacja](docs/APPLICATION.md) · [Klient i symulator](docs/CLIENT.md) · [DTP 1.2](protocol/DTP_SPEC.md)
- [Zasady przyszłego programowania](docs/SAFE_PROGRAMMING.md) · [Plan pierwszego uruchomienia](docs/HARDWARE_VALIDATION_PLAN.md)

Nie stosować bitstreamów z naruszeniami STA. Przed pierwszym użyciem zweryfikować cel JTAG i stany bez DUT. Sprawdzić zapas amplitudy DQ po stronie 5 V U3. Dodatni slack wewnątrz FPGA nie potwierdza parametrów na podstawce.
