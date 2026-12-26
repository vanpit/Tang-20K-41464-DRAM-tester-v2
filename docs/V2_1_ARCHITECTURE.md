# V2.1.0 — gdzie powstaje następny cykl

**Decyzja: B, bufor następnej operacji + aktywny deskryptor w PHY.** Nie jest to szybki generator całej fazy. W strumieniu nie czekamy z przygotowaniem operacji na zakończenie poprzedniej. Zegar 27 MHz nadal musi dostarczyć kolejne żądanie przed terminem. W sprawdzonych przebiegach nie wydłużyło to ani jednego okresu RAS. Nie jest to gwarancja dla dowolnych ręcznych ustawień.

|Wariant|Ścieżka do Fmax i koszt|Deterministyczność|Koszt sprawdzenia|
|---|---|---|---|
|A: wszystko poza obsługą hosta w PHY|Szerokie dodawanie statystyk, BSRAM, PRBS i wybór kolejnego adresu pod budżetem 4,12 ns przy 243 MHz. Mało CDC.|Pełna lokalność, jeśli zamknie się STA.|Przeniesienie RMW i arbitrażu hosta; nowe ryzyka rozliczania błędów.|
|B: przygotowany deskryptor|Dodatkowe rejestry i CDC. Pozostawia na 27 MHz złożoną logikę faz, liczniki i bitmapę.|Dokładne okresy, gdy slot gotowy. Sterowanie przerwami wolniejsze.|Jeden niezakończony dostęp i jeden oczekujący; można sprawdzić wycofanie przed CAS.|
|C: szybka maszyna faz|Lokalny generator, kontekst March, PRBS, refresh, podwójny bufor faz i kolejka wyników.|Najlepsza niezależność od hosta i 27 MHz wewnątrz fazy.|Trzeba udowodnić kolejność, pełność kolejki błędów i granice faz przy każdej kombinacji.|

Tylko B wdrożono i zmierzono w P&R. Oceny A/C są inżynierskie, nie wynikami budowy. Dla B nawet przy 53 taktach na operację (7,57 okresu referencji) uzyskano ciągłość. Kolejka 4 pozycji ani przenoszenie wszystkich generatorów do PHY nie skróciłyby już tego profilu bez zmiany samych timingów. Ceną pozostają potencjalne luki przy niedopełnieniu bufora i osobny tryb niestrumieniowy.

## Wydanie, wykonanie, rozliczenie

1. [Sekwencer](../fpga20kprimer/src/sequence_engine.sv) 27 MHz określa adres, fazę, operację, dane i kierunek. [Kontroler](../fpga20kprimer/src/controller.sv) arbitruje RAS-only, utrzymuje żądanie i dane aż do potwierdzenia. Rejestry startowe ograniczają obciążenie ścieżki. Po stronie szybkiej są cztery stopnie żądania, dwa danych. Nie jest to arbitralny asynchroniczny FIFO.
2. [PHY](../fpga20kprimer/src/phy.sv) zamraża operację przy przyjęciu. W strumieniu od razu zwraca kredyt przez ACK, a 27 MHz zapamiętuje metadane aktualnego dostępu i przygotowuje następny. Zmiana wzorca lub kierunku nie zmienia już trwającej operacji. Po pobraniu DQ porównanie maskowane i decyzja o lokalnym zatrzymaniu są potokowe.
3. RAS↑ odwraca oddzielny znacznik rozliczenia operacji danych. Sygnały powrotne są rejestrowane na ujemnym zboczu fast. Dopiero rozliczenie aktualizuje [diagnostykę](../fpga20kprimer/src/diagnostics.sv). FIFO: pierwsze 32 rekordy i niezależny ostatni, liczniki nasycane; oddzielne RMW bitmapy OR. Odczyt diagnostyczny ustępuje RMW. Odstęp dostępów jest wielokrotnie większy niż dwa cykle potrzebne na RMW. Po utracie rekordów nie wnioskuj o pojedynczym błędzie z jednej obserwacji.
4. STOP i PAUSE blokują nowe wydania danych. Żądanie wycofane przed przyjęciem wraca jako odrzucone i nie przesuwa sekwencera. Gdy sygnał dotrze po przyjęciu, bieżący cykl kończy się normalnie. PAUSED utrzymuje refresh; STOP opróżnia potok, izoluje, odlicza zwłokę i wyłącza sterowanie zasilaniem. Nie ma gwarancji odcięcia w momencie kliknięcia w UI. Przy limicie błędów wcześniejsza informacja o ostatnim dopuszczalnym błędzie i lokalna blokada PHY zapobiegają spekulacyjnemu W po błędnym R. Utrata LOCK ma wyższy priorytet: natychmiastowa izolacja, wynik FAULT, bez wznawiania.
5. Przy inicjalizacji, Presence Check, ręcznych dostępach, przerwie XOR 4 ms i retencji działa potwierdzenie na końcu. To celowe: zegar 27 MHz pozostaje widoczny w odstępach. Praca autonomiczna T2 wykorzystuje zatwierdzoną parę CONFIG/TIMINGS. Zmiana proponowanego profilu po teście nie zmienia zapisanego kontekstu uruchomienia.

## Zbocza i przerwy

Dla planu [COL, CF, S, CR, RR, EP, L, F], w taktach T od RAS↓: kolumna COL, CAS↓ CF, próbka S+F/2, CAS↑ CR, RAS↑ RR. PHY kończy zajętość strumienia przy EP−L−1, kolejny deskryptor przejmuje adres i DIR przy EP−L, następny RAS↓ przy EP. U3 jest wyłączony od RR do trzech taktów przed kolejnym RAS. Wymagamy EP−RR ≥ max(ceil(115 ns/T), L+ceil(40 ns/T)+1). Wczesne zwolnienie sterowania FPGA przy wyłączonym U3 nie skraca precharge pamięci. Przyjęty plan obejmuje zmianę kierunku; nie dodajemy osobnej kary do RW/WR.

- W ciągłym RR/WW/RW/WR: tRC=EP·T, tRP=(EP−RR)·T. Przy stałym RR są zależne. Zmiana samego żądanego tRC poniżej minimum nie przyspieszy cyklu: aplikacja pokazuje maksimum ograniczeń, a niezrealizowany punkt sweep jest INVALID.
- R→REF→R: dwa odstępy RAS, jeden podwojony odstęp operacji danych. Refresh ma priorytet przy najbliższym wolnym zgłoszeniu, nie wywłaszcza przyjętego cyklu. Budżet zachowuje ujemną resztę. Przekroczony watchdog oznacza FAULT, nie pozytywny wynik. Zwykła zmiana fazy sama nie wymaga przerwy.
- Monitor mierzy kolejne RAS↓ w fazie testowej (z refresh, bez inicjalizacji i Presence); host pobiera go po zakończeniu. Zapisuje min/sumę/max, liczbę par, odstępy >EP i znaczniki pierwszego maksimum. Przyczyny można zestawić z trybem, liczbą refresh, stanem pauzy i spóźnieniami. **Nie ma rejestru przyczyny każdej luki** ani pełnej historii wierszy. Okresy liczone modulo 2³², przy 189 MHz pojedyncza luka ≥22,73 s jest niejednoznaczna; po 2³²−1 parach agregacja ustaje. Brak pary nie jest pomiarem zerowego tRC.

[Protokół](../protocol/DTP_SPEC.md) · [P&R](V2_1_TIMING_OPTIMIZATION.md) · [Benchmark](V2_1_BENCHMARKS.md) · [Weryfikacja](V2_1_REGRESSION.md)
