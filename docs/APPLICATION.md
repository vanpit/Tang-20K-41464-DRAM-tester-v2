# 41464 DRAM Tester v2 • Windows x64

## 2.2.0 • Diagnostic Assistant & Interactive Help

Nawigacja: ASYSTENT → TEST → TIMINGI → RETENCJA → CHARAKTERYSTYKA → HISTORIA → URZĄDZENIE. Pierwsze otwarcie lub migracja ustawień bez pola Tab prowadzi do asystenta. Potem przywracana jest ostatnia karta. Kafelki układają się w trzy lub dwie kolumny. Przy mniejszym oknie przewijaj zawartość.

[Procedury i ograniczenia](DIAGNOSTIC_ASSISTANT.md) · [etykiety wyniku](DIAGNOSTIC_RULES.md) · [podręcznik F1](CONTEXT_HELP.md) · [odczyt wykresów](INTERPRETING_RESULTS.md). W TEST pod profilem sprawdź rzeczywisty moment próbki planu. W TIMINGACH wybierz nazwę lub wymiar. W HISTORII użyj „Raporty asystenta” do odtworzenia serii. Dolny eksport nadal dotyczy pojedynczej sesji; wewnątrz raportu wybierz Zapisz raport. Zrzuty, w tym 35 natywnych ujęć macierzy DPI, powstają w verification przy EXE. Indeksy audytu 0–5 zachowują poprzednie znaczenie; 6 oznacza asystenta.

## Poprzednie wydania

**2.1.0** — [aktualne ćwiczenia i ilustracje](Instrukcja.html), [wyniki bieżące](V2_1_REGRESSION.md). Timingi: plan wielocyklowy i osobno cyfrowy monitor lub Model, analizator 16×4, opcja zbocza. Charakterystyka: podgląd planu, efektywne osie, osobne granice Y i powtórzenia. Urządzenie: rzeczywisty stan po synchronizacji LOCK, utraty, kontrola DUT i capabilities. Po drops kolor różowy ≥1 oznacza nieznaną powtarzalność. W DEMO nie korzystaj z czasu animacji jako benchmarku.

## Poniżej historia i podstawy obsługi 2.0

## Audyt wyrównania — Windows, 26.12.2026

Wersja Release po poprawkach: **10 332 sprawdzenia geometrii bez błędów** w tej próbie, 59/59 testów .NET. Liczba sprawdzeń zależy m.in. od liczby zrealizowanych wierszy list. Testy są lokalne i nie wymagają sprzętu.

```powershell
& '.\application\publish\win-x64\DramTester.exe' --demo --verify-ui --audit-layout
```

W katalogu `verification` przy EXE powstają `check.log`, zrzuty stanów `state-*.png` i **30 zrzutów okna Windows** `native-<rozmiar>-<dpi>dpi-<karta>.png`. Numery 0–5 odpowiadają kartom od Testu do Urządzenia. Nie mylić z odrębnymi renderami RenderTargetBitmap. Test używa osobnej bazy i okna bez ramki systemowej. Win32 WM_DPICHANGED trafia tylko do okna testowego; sprawdzane są RenderScaling i rzeczywisty rozmiar klienta, a PrintWindow zapisuje obszar klienta. Nie zmieniano DPI systemu ani nie testowano fizycznego przenoszenia między monitorami.

| Obszar klienta w DIP | DPI | Zrzut w pikselach |
|---|---:|---|
| 1440 × 900 | 96 (100%) | 1440 × 900 |
| 1920 × 1080 | 96 (100%) | 1920 × 1080 |
| 1280 × 800 | 120 (125%) | 1600 × 1000 |
| 1440 × 900 | 144 (150%) | 2160 × 1350 |
| 1280 × 700 | 192 (200%) | 2560 × 1400 |

[Audyt](../application/src/App/LayoutAudit.cs) po ułożeniu kontrolek przelicza Bounds na piksele okna. Porównuje krawędzie pól i etykiet, wysokości i szerokości grup, środki ikon i podpisów, wcięcia kart, widoczność zaznaczenia i kolumny tabel z nagłówkami. Przy nieparzystej różnicy rozmiarów środek zaokrągla się do najbliższego piksela (maks. pół piksela). W grupach równych przycisków reszta trafia do odstępów, nie do szerokości przycisku. Dodatkowe próby porównują pozycje po rozłączeniu, wznowieniu połączenia, zmianach stanu, postępu i przy długich licznikach. Błąd kończy sprawdzenie niezerowym kodem wyjścia.

Wspólne style: [App.axaml](../application/src/App/App.axaml). Wysokości w DIP: 32 pola i przyciski, 44 główne akcje, 36 nawigacja, 28 kolejność algorytmów. Przy niewielkiej wysokości zawartość formularzy jest przewijana niezależnie od przycisków startu i zatrzymania.

## Budowanie i bezpieczna próba

W katalogu głównym projektu, PowerShell i .NET 10 SDK:

```powershell
dotnet build application/src/App/App.csproj -c Release
dotnet publish application/src/App/App.csproj -c Release -r win-x64 --self-contained true -o application/publish/win-x64
& '.\application\publish\win-x64\DramTester.exe' --demo
```

Wersja samodzielna wymaga **całego** katalogu publikacji, nie tylko EXE. Program nie jest programatorem. W trybie DEMO nie wylicza fizycznych portów, nie otwiera ich i nie steruje żadnym sprzętem. Bez flagi startuje rozłączony i zaznacza ostatnio wybrany port COM, jeśli jest dostępny. Gdy portu brakuje, lista pozostaje bez zaznaczenia; odświeżenie przywraca zapamiętany wybór, gdy port wróci. Połączenie zawsze wymaga kliknięcia **Połącz**. Obecnie 115200, 8N1. Numer COM nie identyfikuje programatora. Przygotowanie fizycznego stanowiska: [plan walidacji](HARDWARE_VALIDATION_PLAN.md).

## Praca

- **Test** — wybierz oznaczenie, klasę, zestaw, rzeczywistą liczbę przebiegów (1–65536) albo tryb ciągły. Przewiń listę algorytmów; strzałka przesuwa pozycję w górę. Niżej są pola zakresu, DQ, seed, metryka oraz 14 scenariuszy DEMO. Do szybkiego obejrzenia wyników wybierz błędy sporadyczne i STANDARD. Domyślne wartości liczbowe są dziesiętne, adresy i pola HEX bez prefiksu. Start i zatrzymanie pozostają poza przewijanym obszarem. Pauza wyłączona dla retencji i przerwy 4 ms. Wyłączenie refresh jest próbą poza normalnymi wymaganiami.
- **Mapa** — oś X to kolumna, Y to wiersz; adres to Y:X w zapisie szesnastkowym. Kółko powiększa wokół wskaźnika. Po powiększeniu przeciąganie przesuwa obraz; Shift + przeciąganie wybiera prostokąt. Podwójne kliknięcie lub 1:1 przywraca całość. Prawy przycisk otwiera akcje adresu, wiersza, kolumny, obszaru, pętli, triggera, schowka i szczegółów. Akcje testowe uruchamiają test z zaznaczonym zakresem. Filtry DQ i rodzaju nie zmieniają liczników. Grafit oznacza brak potwierdzenia lub ukryty błąd, nie wynik PASS. Czerwień wymaga co najmniej dwóch obserwacji. Z powodu ograniczonej liczby rekordów po stronie sprzętowej liczba trafień stanowi dolną granicę; bitmapa jest maską OR. Urządzenie nie przesyła mapy poprawnych komórek w trakcie testu: pełne potwierdzenie zakresu pojawia się po ukończeniu, w DEMO również w czasie rzeczywistym.
- **Timingi** — wybierz profil lub importuj [JSON](../profiles/), zmień wartości w tabeli, porównaj liczbę taktów, efekt i błąd kwantyzacji. „Limit” oznacza ograniczenie układu, nie osobne wyjście. U dołu tabeli są parametry inicjalizacji, refresh i kalibracji. Przeciągaj zbocza CAS, koniec RAS lub marker SAMPLE w widoku READ; kółko zmienia zoom, przeciąganie tła przewija. Widoki łączone i inicjalizacja pokazują przykładową parę cykli, bez przerwy między rozkazami ani pełnej zwłoki po włączeniu. To diagram programu PHY, nie odczyt oscyloskopu. Trigger zdarzeń zależnych od danych nie jest przewidywany przez diagram. Przy zmianie częstotliwości raportowanej przez HELLO generowany jest profil odpowiedniej klasy dla nowego zegara, np. 162 zamiast 189 MHz. Nie stosuj profilu JSON z innej częstotliwości.
- **Retencja** — w DEMO wybierz „Słaba retencja”. Zakres 1–1000 ms, krok liniowy lub mnożnik logarytmiczny większy od 1. Pierwszy wykryty błąd i mapa najsłabszych komórek dotyczą najmniejszego kompletnego punktu z błędami. Kliknięcie wykresu lub wiersza pokazuje mapę danego punktu. Nie jest to pomiar retencji samej komórki niezależny od aktywacji wiersza.
- **Charakterystyka** — w DEMO wybierz „Zbyt wolna pamięć”. X i opcjonalne Y są wartościami żądanymi w ns. Krok dodatni, kierunek wynika z granic. Graniczne PASS jest ponawiane na żądanie. Kolor zielony oznacza wynik w progu liczby błędów, czerwony powyżej, szary punkt niepełny. Δ to odstęp między min. PASS i maks. FAIL, nie gwarantowany margines układu; przy wielu Y i niemonotoniczności oceń każdy przekrój osobno. Limit 1024 punktów przed powtórzeniami. Mapa nie stanowi certyfikacji katalogowej.
- **Historia** — lokalny SQLite w `%LOCALAPPDATA%\41464 DRAM Tester v2`, rozdzielone `demo.db` i `measurements.db` oraz oddzielne ustawienia okna. Przycisk porównania zapamiętuje sesję odniesienia; następnie wybierz inną. Odtworzenie konfiguracji nie uruchamia testu. JSON eksportuje pełne dane, CSV jest zestawieniem. Eksport na dole okna dotyczy bieżącej sesji, przyciski na kartach — wybranej sesji lub serii. Pełny przebieg może mieć niepełny dziennik błędów: odczytaj licznik odrzuconych rekordów.
- **Urządzenie** — PING, identyfikacja, stan sterowania DUT (nie pomiar napięcia), konfiguracja pracy z przycisku, trigger, ręczne LED i powrót do automatu. W trybie ręcznym LED nie traktuj ich jako wyniku. Do pojedynczych operacji wymagana jest aktywna sesja zasilania z timeoutem. Bezpieczna próba teraz wyłącznie w DEMO.

## Architektura i weryfikacja

Avalonia 11.3.24, CommunityToolkit.Mvvm 8.4.2, .NET 10. [Shell i model widoku](../application/src/App/App.cs) koordynują asynchroniczne akcje, anulowanie, połączenie i odświeżanie do 10 Hz. [Style](../application/src/App/App.axaml) są wspólne; widoki budowane są z natywnych kontrolek i własnych rendererów. Jedna bitmapa BGRA 256 × 256 na mapę, skalowanie nearest-neighbour. [Core](../application/src/Core/) odpowiada za transport, DTP, scenariusze i SQLite. Zestawy niestandardowe i prostokąty niewspierane natywnie przez FPGA są wykonywane jako kolejne przebiegi pod kontrolą PC; każdy ma osobny Run ID i wpis historii. Wyświetlany wynik dotyczy danego przebiegu, nie sumy całej kolejki. Takie serie wymagają połączenia do zlecania kolejnych etapów.

Test regresyjny okna na Windows:

```powershell
& '.\application\publish\win-x64\DramTester.exe' --demo --verify-ui
```

Zapisuje PNG i `check.log` w podkatalogu `verification` obok EXE, z osobną bazą testową. Sprawdza działające okno i renderuje jego zawartość przez Avalonia RenderTargetBitmap; nie zmienia globalnego DPI ani ustawień Windows. Obejmuje rozłączenie i połączenie, test, pauzę, wznowienie, zatrzymanie, wybór zakresu, sukces, awarię PLL, wykrycie błędów, serie i historię. Czas CPU obejmuje generowanie obrazów i przyspieszone testy, nie jest pomiarem CPU programu w spoczynku. Fizyczne przejścia między monitorami DPI, działanie urządzeń wejściowych i rzeczywista transmisja wymagają odrębnej próby. W załącznikach była wyłącznie specyfikacja tekstowa, więc interfejs korzysta z jej palety i układu, bez porównania pikselowego z niedostępną makietą.

### Próba Release z 26.12.2026

Wynik: kod wyjścia 0. Uruchomiono samodzielny EXE win-x64 z obiema flagami. Sprawdzono cztery profile dla 162 i 189 MHz, sześć kart, ponowne połączenie, pauzę, wznowienie, przerwanie, wybór prostokąta 0123–0542 oraz PASS, FAIL i FAULT. W symulatorze zweryfikowano również PING, LED ręczne i automatyczne, zmianę triggera oraz zapis i odczyt A spod adresu 4132 w sesji ręcznej. Żadna operacja nie dotyczyła fizycznego urządzenia.

Seria DEMO: 8 punktów retencji, 25 punktów Sample i 75 punktów Sample × tRCD (łącznie z powtórzeniami). W syntetycznym scenariuszu słabej retencji pierwsze błędy przypadły na 4 ms; w scenariuszu wolnego układu przy granicy próbkowania ostatni FAIL był dla żądanych 190 ns, pierwszy PASS dla 195 ns. Nie są to dane rzeczywistej pamięci.

Utworzono 20 renderów. Rozmiary logiczne okna: 1280 × 800, 1440 × 900, 1920 × 1080 i 2560 × 1440. Skale renderowania: 1, 1,25, 1,5 i 2, w tym 3840 × 2160 pikseli z widoku Full HD. W kolejnych iteracjach poprawiono m.in. obcięte wartości pól, kontrast list połączenia, osie mapy 2D i ponowne podpinanie kontrolek po zmianie zestawu. Ostatnia próba: 11,67 s czasu ściennego, 9,34 s czasu procesora i 332 607 488 B szczytowego zestawu roboczego procesu, łącznie z generowaniem PNG i bazą testową.
