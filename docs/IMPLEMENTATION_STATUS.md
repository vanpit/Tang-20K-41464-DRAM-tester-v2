# Status V2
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
