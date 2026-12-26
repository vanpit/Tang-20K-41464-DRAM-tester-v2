# Co mierzy tester 2.1

**Krok cyfrowy ≠ niepewność ≠ dokładność absolutna.** Przy 189 MHz impulsy sterujące mają siatkę 5,291 ns, DQ nominalnie 2,646 ns. Przy 243 odpowiednio 4,115 i 2,058 ns. Potwierdzono wybór próbki w symulacji i fizyczne użycie IDDR w implementacji, nie kalibrację na PCB. Nie ma podstaw do przypisywania wynikom dokładności ±½ kroku. Wypełnienie inne niż 50% daje naprzemiennie różne odległości próbek.

## Tor 1.1 i marginesy

[Połączenia i źródła katalogowe](HARDWARE.md) · [limity 41464](DRAM_TIMINGS.md). U1/U2 SN74AHCT245: 5 V, FPGA 3,3 V steruje A→B. U3 SN74LVC8T245: A=3,3 V, B=5 V, odczyt B→A, zapis A→B, sterowanie po stronie A. **Ryzyko statyczne:** 2,4 V gwarantowanego VOH przykładowego MB81464 nie pokrywa progu 3,5 V U3 przy VCCB=5 V. Nie oznacza to zmierzonego deficytu 1,1 V na konkretnym DUT. Zwiększenie czasu ani liczby próbek nie naprawi nieodpowiedniego poziomu. W dostępnej lokalnej dokumentacji nie znaleziono pełnych tabel TI dla obu kierunków, obciążeń i PVT. Zachowano wcześniejsze dane projektu; nie deklarujemy ponownego potwierdzenia wartości granicznych przez producenta.

Dla każdego zbocza oddzielnie: czas najpóźniejszego pojawienia się danych na wejściu FPGA to maksimum z dróg RAS+tRAC, CAS+tCAC, COL+tAA, OE+tOE (każda zawiera własne tCO FPGA, AHCT i ścieżkę do DUT), powiększone o drogę DQ przez U3 i PCB. Należy też uwzględnić najpóźniejsze włączenie U3. Próbka musi nastąpić później o setup, skew i jitter. Druga nierówność: próbka+hold+niepewność musi poprzedzać **najwcześniejsze** zwolnienie danych przez CAS/OE/RAS lub wyłączenie U3; dla tOFF min nie zakładać zapasu. Dla zapisu sprawdzić tDS/tDH, tWP i relację WE do CAS na podstawce. Oddzielnie: ostatni aktywny sterownik + tDIS(max) przed DIR i pierwszym włączeniem przeciwnej strony, margines do tEN(min), brak nakładania mimo różnych opóźnień narastania i opadania.

Domyślne składniki hosta: wyjście 6 + AHCT 13 + powrót 12 + setup 6 = 37 ns. To założenia, nie parametry gwarantowane. Limit wynosi max(42 ns, suma), więc pozostaje nominalnie 5 ns ponad model, nie dowód pokrycia PCB, jitteru, rozrzutu kanałów i PVT. Przy 189 MHz samo ceil(42/T) = 8 T = 42,328 ns. Dla 33 Ω dodatkowe 10 pF dają stałą RC 0,33 ns (przykład wrażliwości, nie pomiar). Sprawdzić obsadę 0/33 Ω, impedancję wyjścia, obciążenie podstawki i sondy; opóźnienie przejścia przez VIH/VIL zależy od amplitudy, nie tylko od RC.

|Profil|Zastosowanie|
|---|---|
|Konserwatywny|Domyślny START po konfiguracji 189 MHz, S=40, EP=69, bez skracania rezerwy; dopiero po weryfikacji elektrycznej.|
|Standardowy|Profile 80/100/120/150 według ograniczeń hosta i RTL; klasy ogólne, nie certyfikat danego producenta.|
|Eksperymentalny|Sweep może wejść przed katalogowy czas danych, nie omija kolejności i izolacji. Wynik dotyczy całego toru.|
|Kalibrowany|Pola budżetu w Timingach i JSON; oznaczenie ręczne dopiero po pomiarach. Zapisać konkretny build, płytkę, napięcia, temperaturę, sondy i skrajne wartości poza profilem. Nie ma wbudowanej kalibracji per pin ani fikcyjnych poprawek.|

## Analizator cyfrowy

Okno 16 nibbli ostatniego odczytu, od S−5T do S+2,5T (S tutaj w jednostkach czasu, przed wyborem fazy). Indeksy 0…15, nominalnie 10 lub 11. Para z taktu N jest rejestrowana na N+1, selekcja w potoku na N+2. Dla każdej linii raportowane są pierwszy trafiony indeks, początek pierwszej serii ≥3, zmiany i liczba zgodnych półtaktów przed nominalną próbką w bieżącej serii (−1 = brak trafienia nominalnego). Zgodność od początku, brak pojedynczego przejścia, krótka seria przy próbce albo na końcu oznaczają niejednoznaczność. Nawet przy dobrym wyniku powtórzyć na tym samym adresie z komplementarnymi zapisami i różnym poprzednim słowem, osobno 0→1 i 1→0. Stare dane i pojemność mogą imitować zgodność. Koniec okna nie jest pomiarem tOFF. Wynik algorytmu zależy od wybranej próbki, nie od głosowania w śladzie.

**Do oscyloskopu**: narastanie i opadanie zasilania DUT, upływy przy wyłączeniu, VOH/VOL po obu stronach U3, opóźnienia min/max i przekroczenia progów każdej linii, OE/DIR/Hi-Z i ewentualny konflikt przy zmianie kierunku, setup/hold, szerokości CAS/RAS/WE, RC i RP na ZIF, rozrzut DQ, jitter/wypełnienie oraz przesunięcie triggera względem zdarzenia. DATA_SAMPLE znakuje bazowy takt S z potokiem, a nie osobne fizyczne zbocze S+½. Użyć pretriggera i uwzględnić opóźnienie wyjścia. Nie wykonywano tych pomiarów.
