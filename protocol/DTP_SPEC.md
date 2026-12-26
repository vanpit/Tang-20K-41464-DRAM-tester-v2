# DTP 1.2 — firmware 0x0210 (2.1.0)

Rozszerzenie addytywne, nie zmienia formatu ramki v1, wersji COBS ani kolejności bajtów. Kody w tym rozdziale szesnastkowe. W HELLO pozostaje DTP1, @4 MHz u16, @6 wersja u16, @8 build u32 = 210000 + 4 × (MHz/27) + 2 × DDR + TRACE (210031/210035/210039 dla pełnych 189/216/243). Build opisuje wariant funkcjonalny; strategię routingu i konkretny FS identyfikuje SHA-256 z raportu. CAPABILITIES bit 18 sesja, 19 potok i monitor, 20 IDDR, 21 historia DQ. Brak bitu oznacza brak funkcji, nie wynik zerowy. Klient 2.1 wymaga bitu 18. Bazowy plik commands.json opisuje publiczne kody 1.0; rozszerzenia 05/06/25/26/27 są obsługiwane bezpośrednio.

- 26: CONFIG i TIMINGS zatrzaśnięte na START (40 B), nie bieżąca propozycja. Czytać wyłącznie w kontekście istniejącego przebiegu.
- TIMINGS @7: 0 zbocze narastające, 1 opadające (+½ T, wymaga bitu 20). CAS↑ ≥ S+3+faza, RAS↑ ≥ CAS↑+3. EP−RR ≥ max(ceil(115 ns/T),lead+ceil(40 ns/T)+1). EP to okres w przygotowanym strumieniu, nie pełen czas ręcznego dostępu.
- 27 GET_METRICS: żądanie bez argumentów, 52 B odpowiedzi. @0 minimum, @4 maksimum, @8 liczba **odstępów** RAS (u32), @12 suma u64, @20 liczba odstępów ponad EP, @24 Run ID, @28 ostatni znacznik u32. Przy count=0 brak pomiaru (min może wynosić FFFFFFFF). @32…39 szesnaście nibbli od najstarszego, niski pierwszy. @40 u32: b0…3 oczekiwane DQ, b4…19 adres, b20 valid śladu. @44 i @48 u32 początek i koniec pierwszego najdłuższego odstępu. Jednostka znaczników: takt fast modulo 2³². Odczyt po zakończeniu; porównaj Run ID. Nie używać śladu bez bitu 21, valid i odczytów algorytmu. Stan FAULT unieważnia dane. [Ograniczenia](../docs/V2_1_ARCHITECTURE.md).
- Sesja nadal wymaga oczekiwania na odpowiedź. Przepełnienie odbiornika nie jest mechanizmem kolejkowania. W razie timeoutu retransmituj identyczną ramkę, nie przydzielaj nowego tokenu.

# Rozszerzenie DTP 1.1 (firmware 0201, build 200100)

Ramka nadal v1. Wymagany bit 18 CAPABILITIES; aplikacja odrzuca starsze firmware. Poniższe zmiany mają pierwszeństwo przed opisem bazowym.

- 05 OPEN: losowe niezerowe u64 sesji, echo. Nowa sesja unieważnia cache, nie zatrzymuje testu. 06 MUTATE: u64 sesji, monotoniczne u32 od 1, u8 oryginalnego kodu, argumenty. Odpowiedź: sesja, token, u8 status, dane (START: u32 Run ID). Dotyczy 11/12/14/20–23/41–44 hex. Jeden klient, jedno żądanie naraz; retransmisja identyczna, token nie może być ponownie przydzielony innym argumentom. Powtórzenie ostatniego tokenu odtwarza odpowiedź, starszy odrzucony. Po resecie wymagane OPEN; odczytaj STATUS przed nową mutacją. Po OPEN RTL odrzuca mutacje bez koperty. To nie jest uwierzytelnianie.
- 25 HEALTH: u32 licznik utrat od konfiguracji, następny u32 b2 utrata po LOCK (0: cold boot), b3 ostatnia utrata podczas testu, b4–7 widziane zera, b8–11 jedynki, b12–15 błędy DUT, b16–21 liczba ukończonych operacji DUT. 26 aktywna para CONFIG+TIMINGS, 40 B.
- CONFIG @1 b6 pomiń DUT (laboratorium), b7 kontynuuj mimo błędu. STATUS @14 b0–3 DQ, b4–5 suboperacja, b6 malejąco, b7 koniec sekwencji; @15 b0 LOCK, b1–3 DUT (0 niesprawdzony, 1 odpowiada, 2 stała, 3 zablokowana linia, 4 podejrzenie). Indeks ukończonych operacji = reads+writes. PASS przy b6 jest warunkowy.

# DTP 1 — DRAM Tester Protocol

Transport dupleksowy UART 8N1, bez kontroli przepływu. Wersja Primer: 115200 baud;
zegar UART 27 MHz, dzielnik 234, rzeczywiste 115384,6 baud (+0,16%).
Parametr BAUD jest stałą syntezy, nie ma negocjacji szybszych trybów.
230400/460800/921600 wymagają innej kompilacji i walidacji sprzętowej.

## Ramka

Wszystkie liczby bez znaku, little endian. Pola przed kodowaniem COBS:

| Offset | Rozmiar | Treść |
|---:|---:|---|
|0|1|wersja 1|
|1|1|1 REQUEST, 2 RESPONSE, 3 EVENT, 4 ERROR|
|2|1|kod komendy lub zdarzenia|
|3|1|flags = 0|
|4|2|Sequence ID, odpowiedź powtarza ID i kod żądania|
|6|2|N = liczba bajtów payload, 0…1024|
|8|N|payload|
|8+N|2|CRC-16/CCITT-FALSE nagłówka i danych|

CRC: poly 1021 hex, init FFFF, refin/refout=false, xorout 0, ASCII
`123456789` → 29B1 hex, na łączu przed COBS: B1 29. Całość koduj COBS,
po niej jeden bajt 00. Kod k = 1…255 poprzedza k−1 niezerowych bajtów.
Pomiędzy blokami dopisz zero po każdym bloku poza k=255. Maks. 1040 B
łącznie z separatorem. Puste separatory ignorowane. HELLO, seq=1:

- raw: `01 01 01 00 01 00 00 00 98 FD`
- wire: `04 01 01 01 02 01 01 01 03 98 FD 00`

Polecenia wersji 1 używają maks. 64 B danych w każdym kierunku. Odbiornik RTL
liczy CRC strumieniowo także dla 1024 B; dłuższy niż 64 B payload poprawnej
ramki v1 nie trafia do rejestrów i zwraca INVALID_PARAMETER. Rozszerzenie
długości komend wymaga negocjacji w następnej wersji. Nie ma fallbacku do V1 ASCII.

## Komendy

Kod hex. „—” oznacza **zero bajtów**, również w poprawnej odpowiedzi:
nie ma prefiksu statusu. Wyłącznie ERROR zawiera kod błędu.

|Kod|Nazwa|REQUEST|RESPONSE|
|---|---|---|---|
|01/02|HELLO / GET_DEVICE_INFO|—|16 B INFO|
|03|GET_CAPABILITIES|—|u32, bit i = obsługa algorytmu i (0003FFFF hex)|
|04|PING|0…64 B|echo|
|10/11|GET_CONFIG / SET_CONFIG|— / CONFIG|CONFIG / —|
|12/13|SET_TIMINGS / GET_TIMINGS|TIMINGS / —|— / TIMINGS|
|14|VALIDATE_CONFIG|—|—, sprawdzenie i atomowe zatwierdzenie bieżącej pary|
|20|START_TEST|—|u32 Run ID|
|21/22/23|STOP_TEST / PAUSE_TEST / RESUME_TEST|—|—, akceptacja, stan końcowy sprawdź przez 24|
|24/30|GET_STATUS / GET_RESULTS|—|64 B STATUS|
|31|GET_ERROR_RECORDS|u8 indeks 0…31 lub 255 = ostatni|24 B RECORD|
|32|GET_ERROR_BITMAP|u16 pierwszy adres podzielny przez 128|64 B, maski DQ parzystych adresów w bitach 3…0, nieparzystych 7…4|
|33|GET_DQ_STATISTICS|—|kolejno DQ0…3 po u64, offsety 0,8,16,24|
|40|READ_CELL|u16 adres|u8 DQ (dolne 4 bity)|
|41|WRITE_CELL|u16 adres, @2 u8 DQ (0…15)|—|
|42|SET_POWER|u8 1 włącz diagnostykę / 0 wyłącz|—|
|43|SET_TRIGGER|@0 u8 tryb, @1 u8 długość 1…255 taktów PHY, @2 u16 adres|—|
|44|SET_LED|u8 bit 7 = ręcznie, wówczas b0 READY, b1 PASS, b2 FAIL; 0 = automat; tylko bezczynny kontroler|—|
|50/51|START_TIMING_SWEEP / START_RETENTION_SWEEP|—|ERROR 7; seriami steruje host, nie pojedynczym cyklem|

Tryby triggera 0…14: OFF, EVERY_OPERATION, READ, WRITE, REFRESH, RAS_ASSERT,
CAS_ASSERT, DATA_SAMPLE, ERROR, FIRST_ERROR, MATCH_ADDRESS, MATCH_ROW,
MATCH_COLUMN, TEST_START, PHASE_START. Dopasowanie wiersza korzysta z wysokiego,
kolumny z niskiego bajtu adresu.

**INFO**: @0 ASCII DTP1, @4 u16 MHz PHY, @6 u16 wersja firmware (0200 hex
= 2.0), @8 u32 Build ID, @12 u16 CRC errors, @14 u16 framing errors (dolne
16 bitów wewnętrznych liczników). Model płytki jest właściwością tego wariantu
firmware, nie unikalnym identyfikatorem fizycznego programatora.

**CONFIG** (32 B):

|Offset|Typ|Znaczenie|
|---:|---|---|
|0|u8|algorytm lub zestaw, lista poniżej|
|1|u8|b0 ciągły, b1 przerwa XOR 4 ms, b2 wyłącz refresh, b3 odwrotny kierunek, b4 krok 256, b5 experimental; reszta 0|
|2|u8|maska DQ 1…15|
|3|u8|klasa 0/1/2/3 = 80/100/120/150 ns|
|4,6|u16|początek i koniec włącznie; dla kroku 256 identyczna kolumna|
|8|u16|liczba przebiegów minus jeden; UI 1…65536|
|10|u16|niezerowy seed|
|12|u32|limit błędów; 0 = kontynuuj|
|16|u16|retencja ms, 1…1000|
|18|u16|interwał refresh w taktach PHY|
|20|u8|liczba wierszy refresh minus 1|
|21|u8|liczba inicjalizacyjnych cykli RAS-only|
|22,24,26|u16|stabilizacja zasilania, opóźnienie startu, okno refresh w µs|
|28|u8|wzorzec retencji 0…15|
|29|3 B|zera|

Algorytmy 0…17: CLASSIC_V1, XOR, MATS+, W/R 0, W/R F, checkerboard,
inverse, walking ones, walking zeros, address bus, data bus, March C−, March X,
MATS++, PRBS, retencja wierszami (rosnąco), STANDARD (Classic i C−),
EXTENDED (Classic, następnie 3…14). Niestandardowa lista = kolejne Run ID.

**TIMINGS** (8 B), każdy parametr u8 w taktach PHY, offsety 0…5 od RAS↓:
zmiana na kolumnę, CAS↓, sample, CAS↑, RAS↑, koniec cyklu; @6 czas od przyjęcia
do RAS↓, @7 zero. Nie są to czasy zmierzone na podstawce ani komplet danych
katalogowych. Host przelicza ograniczenia na zdarzenia przed wysłaniem.

**STATUS**: @0 u8 stan (0 OFF, 1 INITIALIZING, 2 READY, 3 RUNNING, 4 PAUSING,
5 PAUSED, 6 STOPPING, 7 COMPLETED, 8 FAILED, 9 ABORTED, 10 FAULT);
@1 u8 aktywny algorytm, @2 u8 faza od zera, @3 u8 zasilanie;
@4 u32 Run ID, @8 u32 przebieg od 1, @12 u16 adres, @14 u8 ostatnie DQ,
@15 u8 LOCK; @16/24/32/40 u64 odczyty, zapisy, błędne odczyty, błędne bity;
@48/52/56/60 u32 unikalne adresy, odrzucone rekordy, refresh, spóźnienia.
Operacje = odczyty + zapisy. Stan przy braku PLL może być nieosiągalny:
brak odpowiedzi nie jest wynikiem PASS.

**RECORD**: @0/4 u32 Run ID i przebieg, @8/9 u8 algorytm i faza,
@10 u16 adres (row=adres>>8, column=adres&255), @12/13/14/15 u8 oczekiwane,
odczytane, maska błędów ((oczekiwane XOR odczytane) AND DQ mask), sample;
@16 u64 czas względny w taktach PHY. Profil dołącz przez Run ID z CONFIG.
FIFO zachowuje pierwsze 32 rekordy bez konsumpcji i niezależnie ostatni.
Mapa podczas testu jest widokiem bieżącym, nie atomową kopią 32 KiB.
Pobierz ponownie po zakończeniu i skontroluj Run ID przed i po odczycie.

## Transakcje, zdarzenia i błędy

1. HELLO → GET_CAPABILITIES → GET_STATUS. Przy powrocie do działającego testu
   odczytaj konfigurację i stan, nie powtarzaj START. Utrata łącza nie zatrzymuje
   pracy autonomicznej.
2. Przy bezczynnym kontrolerze SET_CONFIG → SET_TIMINGS → VALIDATE_CONFIG →
   START_TEST. SET_CONFIG i SET_TIMINGS aktualizują tylko propozycję.
   VALIDATE_CONFIG, zdalny START_TEST lub SET_POWER 1 po walidacji przenosi
   oba bloki równocześnie do konfiguracji aktywnej. T2 używa ostatniej
   zatwierdzonej pary. GET_CONFIG i GET_TIMINGS zwracają parę aktywną
   podczas pracy, proponowaną w spoczynku. Aktywny test blokuje modyfikację.
   STOP kończy bieżącą transakcję.
   Nie wysyłaj PAUSE przy precyzyjnej retencji ani przerwie XOR.
3. Tryb ręczny: SET_POWER 1 → czekaj na READY → odczyty/zapisy →
   SET_POWER 0. Watchdog ok. 10 s bez operacji. Sam PING nie przedłuża zasilania.
4. Najwyżej jedno niezakończone żądanie. Host ponawia po 800 ms do 3 prób
   łącznie tym samym Sequence ID; pasować muszą kod i numer. Pamiętany jest
   ostatni zaakceptowany START i Run ID do następnego skutecznego START
   przez DTP lub resetu. Nie używaj ponownie tego ID do nowego START.
   Nie zakładaj trwałości numerów po utracie LOCK. W przypadku niepewności
   po mutacji odczytaj stan przed kontynuacją.
5. Kod zdarzeń 1…9 (EVENT, seq=0, payload u32 Run ID): DEVICE_READY,
   TEST_STARTED, PROGRESS, PHASE_CHANGED, ERROR_DETECTED, TEST_COMPLETED,
   TEST_ABORTED, DEVICE_FAULT, FIFO_OVERFLOW. RTL scala oczekujące zdarzenia
   danego typu, ogranicza częstotliwość do 200/s i preferuje odpowiedź na
   granicy pakietu. Zdarzenia mogą być opóźnione, scalone lub pominięte.
   Źródłem rozstrzygającym jest STATUS, nie kolejność zdarzeń.
6. ERROR, payload jeden u8: 1 BUSY, 2 INVALID_STATE, 3 INVALID_COMMAND,
   4 INVALID_PARAMETER, 5 INVALID_TIMING, 6 UNSUPPORTED_VERSION,
   7 UNSUPPORTED_FEATURE, 8 CRC_ERROR, 9 BUFFER_OVERFLOW, 10 INTERNAL_ERROR.
   0 oznacza wewnętrzne OK. RTL nie odpowiada na zły CRC, złe COBS ani
   niekompletną ramkę (nie można ufać ID); porzuca dane po przerwie 320 bitów
   lub błędzie STOP. Po błędzie nadaj separator i ponów. Nieznana wersja
   z prawidłowym CRC daje ERROR 6 w formacie v1. 8 i 9 zarezerwowane.

## Odtwarzanie

Źródło kodów: [commands.json](commands.json). Uruchom z katalogu repozytorium
`python protocol/generate.py` i `python application/generate.py`.
[Wektory](test-vectors.json) zawierają surowe ramki z CRC i pełne ramki UART.
`python fpga20kprimer/sim/dtp_test.py --integration` sprawdza pinowe RX/TX RTL
oraz generację i dekodowanie przez produkcyjny kodek C#. Test używa uproszczonego
odbiorcy komend (HELLO zwraca tylko sygnaturę); nie zastępuje testu rejestrów
ani pomiaru UART na płytce. Dodatkowy test
`python fpga20kprimer/sim/dtp_test.py --top 189` podłącza kodek aplikacji
do właściwego top, fizycznych sygnałów UART z DIV=234 i symulowanej podstawki
DRAM. Używa behawioralnego źródła zegara zamiast IP PLL i weryfikuje
HELLO, PING, SET_CONFIG, START, ponowny START po zakończeniu tego samego
Run ID oraz GET_STATUS dla 16 adresów Classic.
