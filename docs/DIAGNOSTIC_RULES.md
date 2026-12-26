# Reguły interpretacji 2.2

[Silnik](../application/src/Core/DiagnosticEngine.cs) działa lokalnie. Obserwacja to licznik, porównanie lub cecha rozkładu. Silna przesłanka oznacza spójny sygnał, możliwa przyczyna wymaga sprawdzenia, a niewystarczające dane ograniczają rozpoznanie. Nie ma estymacji procentowych.

| Nr | Reguła i dowód | Alternatywa / dalsza próba |
|---|---|---|
|1–2|Jeden logiczny adres lub 2–16 bez dominującej osi.|Nie utożsamiaj słowa z kondensatorem. Powtórz okolicę.|
|3–4|Przy ≥2 adresach co najmniej 80% błędnych słów w wierszu lub kolumnie.|Próg opisowy, nie prawdopodobieństwo. Sprawdź inne wzorce.|
|5|Wszystkie błędne bity funkcjonalne dotyczą jednej DQ przy ≥4 adresach.|Porównaj Data bus i drugi egzemplarz.|
|6–7|W ≥2 dostępnych rekordach błędu bitu odczyt zawsze 0 lub zawsze 1.|To hipoteza stuck-at. FIFO może nie zawierać przeciwnego kierunku.|
|8–9|≥2 odczyty March/MATS z błędną wartością 0 po oczekiwanej 1 albo odwrotnie.|Nie rozstrzyga przejścia, stuck-at i sprzężeń. Powtórz MATS++.|
|10|Address bus: ≥4 adresy i rekordy, jedna jednobitowa maska, brak błędów w wykonanym Data bus.|Podejrzenie aliasu, nie dowód. Porównaj pary adresów.|
|11–12|≥4 adresy w równych odstępach 2ⁿ > 1. Krok lub sygnatura aliasu sugeruje dekoder.|Rozkład logiczny może wynikać z multipleksowania lub DQ.|
|13–14|W ≥2 kompletnych etapach tego samego algorytmu porównaj wystąpienie i pierwszy adres.|Ten sam pierwszy adres przy każdym FAIL wzmacnia powtarzalność. Zmienność miejsca nie musi oznaczać sporadyczności czasowej.|
|15|Odniesienie bez błędów, wszystkie niezgodności przy wcześniejszym Sample.|Powtórz z późniejszą próbką i sprawdź tor.|
|16|4 ms poprawne, pełne punkty, wszystkie błędy powyżej 4 ms.|Poza założeniem profilu. Sprawdź wzorzec i warunki cieplne.|
|17–18|Presence NoResponse lub BusStuck: brak zmiany na całej magistrali albo części DQ.|Nie rozstrzyga braku kości, kontaktu i uszkodzenia.|
|19|Checkerboard lub odwrotny: liczba zmian względem znanego poprzednika = liczba błędnych odczytów = unikalne adresy, bity = 4 × błędy.|Porównaj dostępne rekordy z poprzednimi danymi, rozkład poprawnych adresów, późniejszą próbkę i inny wzorzec.|
|20|Niepewne Presence lub ponad połowa zakresu z błędami funkcjonalnymi.|Podejrzenie podstawki lub toru. Porównaj z dobrą pamięcią.|

Dla 0000–FFFF i rosnącej szachownicy jest 256 × 255 przejść wewnątrz wierszy. Na zmianie wiersza parzystość obu współrzędnych zmienia się jednocześnie. Pierwsza próbka nie ma znanego poprzednika. Zatem 65 280 niezgodności i 261 120 bitów **pasuje** do hipotezy, ale jej nie dowodzi. Nie przenoś tej liczby na inny zakres lub kolejność. Scenariusz DEMO „Poprzednie dane” modeluje ten efekt poniżej umownego progu.

Priorytet: FAULT, brak odpowiedzi, przerwanie, niestabilność, niejednoznaczność, powtarzalne błędy lub poprawność w badanych warunkach. „Wykryto uszkodzenia” oznacza odtwarzalne niezgodności funkcjonalne, nie lokalizację defektu na krzemie. Utracone rekordy osłabiają wniosek o kierunku i powtarzalności, ale nie unieważniają same przez się kompletnej mapy. Raport nie stwierdza autentyczności układu.
