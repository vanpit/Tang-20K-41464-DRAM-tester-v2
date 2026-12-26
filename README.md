# 41464 DRAM Tester v2

**Pierwszy raz z testerem?** Otwórz [ilustrowaną instrukcję krok po kroku](docs/Instrukcja.html) w przeglądarce. Działa bez internetu. Rozdziały 1–4 pokazują pierwsze ćwiczenia w DEMO, a 7–8 połączenie z płytką i test kości.

Lokalny tester 65536 × 4 dla Tang Primer 20K, Lite Dock, PCB 1.1, ZIF DIP18. Wariant referencyjny: **189 MHz**. [Wyniki offline](docs/TEST_RESULTS.md) i [stan implementacji](docs/IMPLEMENTATION_STATUS.md). Nie wykonano testów fizycznych. Dostępy do pamięci są destrukcyjne.

## Uruchomienie bez sprzętu

PowerShell z katalogu projektu. Gotową publikację można uruchomić pierwszym poleceniem; reszta służy do odtworzenia kompilacji i testów.

```powershell
& '.\application\publish\win-x64\DramTester.exe' --demo
dotnet publish application/src/App/App.csproj -c Release -r win-x64 --self-contained true -o application/publish/win-x64
python tools/test.py --quick
python tools/test.py
python fpga20kprimer/scripts/build.py --mhz 189
```

Wymagania do budowy: .NET 10 SDK, Python 3.10+, OSS CAD Suite z Icarus, Gowin Education. Aplikacja self-contained nie wymaga SDK. W DEMO wybierz scenariusz i START. Bez tej flagi aplikacja nie otwiera automatycznie COM. VS Code: [zadania](.vscode/tasks.json) nie uruchamiają programatora. Kompilacja nie zmienia sprzętu. Pliki binarne i wydruki robocze pozostają lokalne poza Git.

## Dokumentacja

- [Audyt V1](docs/V1_AUDIT.md) · [Płytka, ryzyko VOH/VIH](docs/HARDWARE.md) · [Piny](hardware/PCB-1.1.md)
- [Architektura](docs/ARCHITECTURE.md) · [Algorytmy](docs/TEST_ALGORITHMS.md) · [Retencja](docs/RETENTION.md)
- [Gowin](fpga20kprimer/PrimerV2.gprj) · [Budowanie](docs/FPGA_BUILD.md) · [Analiza STA](docs/TIMING_ANALYSIS.md)
- [Timingi DRAM](docs/DRAM_TIMINGS.md) · [Profile](profiles) · [Kalibracja](docs/CALIBRATION.md)
- [Aplikacja](docs/APPLICATION.md) · [Klient i symulator](docs/CLIENT.md) · [DTP v1](protocol/DTP_SPEC.md)
- [Zasady przyszłego programowania](docs/SAFE_PROGRAMMING.md) · [Plan pierwszego uruchomienia](docs/HARDWARE_VALIDATION_PLAN.md)

Nie stosować bitstreamów z naruszeniami STA. Przed pierwszym użyciem zweryfikować cel JTAG i stany bez DUT. Sprawdzić zapas amplitudy DQ po stronie 5 V U3. Dodatni slack wewnątrz FPGA nie potwierdza parametrów na podstawce.
