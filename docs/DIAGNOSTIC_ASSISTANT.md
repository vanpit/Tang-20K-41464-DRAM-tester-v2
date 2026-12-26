# Asystent diagnostyczny 2.2.0

Pierwsza karta, potem otwierana jest ostatnio używana. DEMO i pomiary mają oddzielne ustawienia oraz bazy. Dane identyfikacyjne asystenta są niezależne od formularza TEST. Ustaw ID przed startem. „Nowa kość” to operacja na formularzu, **nie potwierdzenie braku napięcia**. Po rozłączeniu stan sterowania jest nieznany.

## Wybór procedury

| Pytanie | Przebieg i ograniczenia |
|---|---|
| Czy odpowiada? | Szybki: 0, F, szachownica i odwrotna, Address bus. Inny od QUICK w TEST. Po PASS przejdź do pełnej diagnostyki. |
| Czy działa w warunkach profilu? | Pełny: Address bus, Data bus (oba walking), 0, F, oba checker, XOR ×8, MATS+, MATS++, March C−, March X, PRBS, na koniec wydzielona retencja 4 ms. Presety 1/3/10 lub licznik. |
| Gdzie jest granica odczytu? | Szybkość: odniesienie Checkerboard 150 ns, potem EXP od późnej próbki do CAS+3T. Podstawowy bada kolejne pozycje, dokładny zaczyna od 4T i uzupełnia otoczenie ostatniego FAIL do trzech prób na pozycję. Rozszerzony: CAS profilu, +2T i +4T, osobne przekroje i mapa. CAS↑, RAS↑, EP i COL pozostają stałe. W READ wraz z CAS↓ przesuwa się OE↓, więc nie da się izolować samego wpływu CAS. |
| Jak długo przechowuje dane? | Odniesienie Checkerboard. Szybki: 4 ms. Standard: od 1 ms, podwajanie i wybrany koniec do 1000 ms. Dokładny: 5 i A po dwie próby oraz środki pierwszego przedziału PASS/FAIL aż do 1 ms. |
| Gdzie powstają błędy? | Analiza: Address bus, Data bus, oba checker, March C−, PRBS, domyślnie trzy przebiegi. Sprawdź mapę pojedynczego etapu, nie tylko OR. |
| Czy stan się zmienia? | Burn-in: wybierz algorytmy i limit PC, liczbę przebiegów lub ręczny STOP. Pełne przebiegi liczone osobno. Można kończyć po wadliwym etapie. Okres zapisu dotyczy raportu; każdy Run ID zapisuje się niezależnie. |

[Definicje i estymacja](../application/src/Core/DiagnosticProcedure.cs) • [Wykonanie](../application/src/Core/DiagnosticRunner.cs) • [Reguły](DIAGNOSTIC_RULES.md).

### Warunki i czas

- Pełny zakres 0000–FFFF, maska F, zapis destrukcyjny. STANDARD używa refresh. Presence to część rozpoczęcia pojedynczego testu, nie odrębna komenda. Po wiarygodnym odniesieniu w charakterystyce wyłączamy powtarzanie Presence przy skracaniu Sample: w przeciwnym razie sam pomiar odpowiedzi stałby się zależny od badanej zmiennej. Nie zmieniaj DUT między etapami.
- Czas planu to model: liczba operacji z sekwencera × EP × T, współczynnik 1,05 (retencja niestrumieniowa 2), 0,22 s narzutu PC na etap oraz 256 × zwłoka. To szacunki, nie benchmark. Każda pełna mapa z błędami wymaga jeszcze 512 bloków po 64 B i obsługi żądań. Przy 115200 baud sam użyteczny ładunek to co najmniej 2,84 s. Pomiary 1000 ms dla dwóch wzorców po dwa razy to co najmniej 1024 s tylko dla tego punktu.
- Przy dogęszczaniu rośnie liczba etapów i zmienia się ETA. PAUZA tylko w obsługiwanych fazach; limit Burn-in to czas zegarowy PC, również podczas pauzy. STOP nie rozpoczyna następnych etapów. Opróżnianie potoku i pobranie danych mogą potrwać dłużej niż limit. Utrata komunikacji nie wysyła skutecznego STOP. Nie zakładaj wyłączenia DUT. Błąd LOCK wymaga nowej próby.
- Raporty: HISTORIA → Raporty asystenta. Wybierz kilka pozycji i porównaj. W raporcie rozwiń szczegóły i wybierz Run ID, aby zobaczyć jego mapę. Przycisk OR przywraca sumę logiczną. „Powtórz test” otwiera plan, nie wysyła START. „Nowa kość” z raportu pozwala ponowić plan po wpisaniu nowego ID. Adaptacyjne punkty zależą od wyników.
- JSON zawiera raport z obserwacjami i zbiorczą mapą; CSV to wiersz na etap; HTML zawiera wektorową mapę i wykres, nadaje się do wydruku A4. Pełne sesje poszczególnych prób pozostają dostępne osobno w HISTORII.
