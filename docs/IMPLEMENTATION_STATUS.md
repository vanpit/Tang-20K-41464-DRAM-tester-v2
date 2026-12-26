# Status • aplikacja 2.2.0, firmware 2.1.0 — tylko offline

Wdrożono [asystenta](DIAGNOSTIC_ASSISTANT.md), lokalną interpretację, trzy formaty eksportu, porównania, [pomoc](CONTEXT_HELP.md), interaktywny diagram i lekcję. Windows x64 self-contained; [weryfikacja](TEST_RESULTS.md). Nie zmieniono zawartości FPGA, poleceń DTP ani profili katalogowych. Brak kwalifikacji elektrycznej. Dalsze rozszerzenia wymagałyby np. rejestracji wielu śladów z adresem i czasem, pełniejszych danych o każdej przerwie RAS, autonomicznej kolejki z limitem czasu oraz sprzętowych czujników temperatury i napięcia. Oscyloskopowa kalibracja toru pozostaje osobną czynnością.

## Status V2.1.0 — tylko offline

- Baza ebcbaea, regresja przed zmianami i odtwarzalna V2.0.1 (5816ea7): [dziennik A](V2_0_1_AUDIT_FIXES.md).
- B: kolejka, oddzielne wydanie i rozliczenie, harmonogram RAS w PHY, IDDR, analizator 16×4, DTP 1.2, aplikacja 2.1.0. Po korekcie nasycania licznika bitów i rozszerzeniu monitora do 52 B ponowiono P&R. Macierze release i release-r2: 189/216/243 dodatnie, 270 odrzucone. Zakończono: [architektura](V2_1_ARCHITECTURE.md), [STA](V2_1_TIMING_OPTIMIZATION.md), [24 porównania](V2_1_BENCHMARKS.md), [regresja i ograniczenia](V2_1_REGRESSION.md). 72/72 .NET, 11914 kontroli DEMO, pełne testy Verilatora. Następny etap badawczy: [kwalifikacja toru](MEASUREMENT_ACCURACY.md), nie została wykonana.
- Prace na main, bez push, bez programatora, portów i ingerencji w V1. Testy aplikacji wyłącznie DEMO.

## Historia V2.0 (nie opisuje aktualnej implementacji)
1. Odczytano V1 3a65501, projekt Primer C, netlistę KiCad 10 i PCB. Główne ryzyka: CE, moment próbki, brak refresh, reset. Repo lokalne main; brak interakcji ze sprzętem.
2. Uzgodniono DTP/1, mapę rejestrów i transport. Osobna domena PHY i handshake jednopozycyjny z 27 MHz; ogranicza koszt szerokich liczników i transportu w ścieżce szybkiej.
3. RAS-only, inicjalizacja, izolacja, 4-stanowy model podstawki i checkery. Podczas resetu awaryjnego model przerywa dostęp razem z wymuszeniem izolacji.
4. Classic 21N, 65 536 słów, 65 536 przebiegów sprawdzone osobno. Odtworzono błąd V1: 26,601 ms bez refresh w MATS+.
5. Wspólny silnik 18 ID (w tym zestawy), mapa 32 KiB, bufor rekordów i 15 trybów triggera. Niezależny odczyt mapy z priorytetem RMW.
6. UART 115200, wersjonowane DTP z COBS i CRC; obsługa powtórzeń START. Komendy serii pozostają zarezerwowane: serię prowadzi PC.
7. Klient .NET, symulator 14 scenariuszy, testy pętli bajtowej i SQLite. 59/59 testów.
8. Aplikacja Avalonia: 6 kart, 9 stanów, 20 renderów Release w DEMO, bez dostępu do COM.
9. Serie retencji, pomiary 1D/2D, zapis historii i eksport. DEMO ma odrębną bazę i dodatkową wiedzę o zweryfikowanych komórkach.
10. Pierwsze STA 189 MHz nieudane. Potok, przesunięcie powrotu, predekodowanie i optymalizacja P&R: finalnie 189 MHz +0,859/+0,211 ns; 216 MHz eksperymentalne; 243/270 odrzucone.
11. Po wykryciu wyścigu przycisku i SET rozdzielono proponowaną i aktywną konfigurację, powtórzono P&R i integrację. Eksport KiCad zapisał domyślne pola .kicad_prl w V1; wycofano tylko ten skutek i potwierdzono brak zmian względem HEAD. Ewentualny kolejny eksport KiCad robić z kopii w build.

Pozostają zagadnienia z [wyników](TEST_RESULTS.md) i [planu weryfikacji](HARDWARE_VALIDATION_PLAN.md), przede wszystkim pomiar DQ, kalibracja i zewnętrzne ograniczenia czasowe. Nie programowano sprzętu.
