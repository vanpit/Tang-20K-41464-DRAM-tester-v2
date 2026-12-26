namespace DramTester.Core;

public record HelpTopic(string Id, string Title, string Short, string Details, int Tab, string Category, string[] Links, string Keywords = "");
public static class HelpService
{
    static readonly Dictionary<string, HelpTopic> topics = new();
    public static IEnumerable<HelpTopic> Topics => topics.Values;
    public static HelpTopic Get(string id) => topics[id];
    public static IEnumerable<HelpTopic> Search(string query) => Topics.Where(t =>
        $"{t.Id} {t.Title} {t.Short} {t.Keywords} {t.Category} {t.Details}".Contains(query.Trim(), StringComparison.OrdinalIgnoreCase));
    static HelpService()
    {
        foreach (string row in Timings.Split('\n', StringSplitOptions.RemoveEmptyEntries))
        {
            var a = row.Trim().Split('|');
            string id = a[0];
            string kind = a[2] switch { "L" => "Limit pamięci / założenie profilu", "P" => "Plan FPGA", "B" => "Budżet lub oszacowanie", _ => "Wartość pochodna / właściwość sprzętu" };
            var details = $"{kind}. {a[4]}\n\nWIĘCEJ  •  {a[5]}\n\nMNIEJ  •  {a[6]}\n\nDOBÓR I ZALEŻNOŚCI\n{a[7]}\n\nINTERPRETACJA\nPorównaj z profilem odniesienia. FAIL po zmianie nie izoluje przyczyny. Limit nie tworzy niezależnego zbocza.\n\nŹródła: TimingProfile, PHY 2.1, DRAM_TIMINGS • MB81464 / HM50464, AC Characteristics.";
            topics.Add(id, new(id, a[1], a[3], details, 1, "Parametry czasowe",
                new[] { "Sample", "tRCD", "tRAC", "tCAC", "tOE", "Kalibracja", "Charakterystyka" }.Except([id]).ToArray(),
                id is "Sample" or "tRAC" or "tCAC" ? "szybkość" : id == "Refresh" ? "odświeżanie" : ""));
        }
        foreach (string row in Algorithms.Split('\n', StringSplitOptions.RemoveEmptyEntries))
        {
            var a = row.Trim().Split('|'); string id = a[0];
            string cost = id switch
            {
                "Presence" => "48 dostępów poza licznikami",
                "Burn-in" => "Suma kosztów wybranych etapów",
                _ => Simulation.Plan(new() { Algorithms = [id], End = 255 }).Sum(x => x.Operations) + " operacji na adres"
            };
            topics.Add(id, new(id, id == "XOR" ? "XOR ×8" : id == "Presence" ? "Presence Check" : id, a[1],
                $"{a[2]}\n\nPRZYKŁAD\n{a[3]}\n\nWYKRYWANIE I OGRANICZENIA\n{a[4]}\n\nKOSZT\n{cost}. Czas rośnie z liczbą operacji, przerw i transmisji map. W = zapisz, R = porównaj; 1 w March to F. ↑ rosnąco, ↓ malejąco. Zmiana kierunku zamienia role wcześniejszych i późniejszych sąsiadów.\n\nFAIL: niezgodność pod maską DQ lub problem Presence. Dalej: {a[5]}. Źródło: sequence_engine i controller 2.1.",
                id == "Retention" ? 2 : id == "Burn-in" ? 6 : 0, "Algorytmy diagnostyczne", ["Mapa", "DQ", "Wyniki"], id == "Retention" ? "odświeżanie retencja" : ""));
        }
        foreach (string row in Manual.Split('\n', StringSplitOptions.RemoveEmptyEntries))
        {
            var a = row.Trim().Split('|');
            topics.Add(a[0], new(a[0], a[1], a[2], a[3], int.Parse(a[4]), a[0] == "FAQ" ? "FAQ" : a[1], a[5].Split(','), a.Length > 6 ? a[6] : ""));
        }
    }
    const string Timings = """
tRAC|RAS access time • dostęp od wiersza|L|Ile czasu może potrzebować pamięć od RAS↓ do danych.|Porównuje tRAC i klasę z ograniczeniami CAS, OE i kolumny.|Może przesunąć minimum Sample w prawo.|Nie ominiesz dolnej granicy klasy w STANDARD.|Wybierz maksimum z katalogu dla konkretnego sufiksu; późny CAS może zdominować odczyt.
tCAC|CAS access time • dostęp od kolumny|L|Czas od CAS↓ do danych na DQ.|Dodaje limit do efektywnego tRCD.|Późniejsze minimum, jeśli ta gałąź dominuje.|Klasa nadal narzuca dolną granicę.|Sprawdź tRCD i OE. MB81464-12: 60 ns, -15: 75 ns; profil 150 zakłada 80 ns.
tAA|Address access time • dostęp od adresu|L|Budżet od wystawienia kolumny do danych.|Dodaje tAA do chwili zmiany adresu COL.|Wymaga dłuższego oczekiwania od COL.|Może nie zmienić maksimum.|Użyj budżetu profilu, jeśli katalog nie definiuje tAA. Sprawdź tRAH.
tOE|Output enable access • włączenie wyjść|L|Czas potrzebny na udostępnienie danych po OE↓.|Na READ OE jest aktywowane razem z CAS.|Może zdominować tCAC.|Nie przyspieszy wyjścia samej pamięci.|Dla MB81464-15 sprawdź tOEA 40 ns zamiast ogólnych 35 ns.
tRCD|RAS to CAS delay • wybór kolumny|P|Odstęp między wyborem wiersza i kolumny.|Wyznacza CAS↓ i na READ również OE↓.|Daje więcej czasu adresowi, mniej na dane przed Sample.|Może naruszyć tRAH + tASC lub minimum PHY.|Zacznij od profilu. Przy stałym tCAS przesuwa się również CAS↑. Poza granicą katalogu tRAC może nie wystarczyć.
tASR|Row address setup • przygotowanie wiersza|P|Wyprzedzenie adresu przed RAS↓.|Programuje lead także dla refresh.|Wydłuża przygotowanie, może wymagać dłuższego końca.|Grozi wyborem złego wiersza.|Co najmniej 40 ns, maksymalnie 32 takty PHY.
tRAH|Row address hold • podtrzymanie wiersza|P|Jak długo po RAS↓ pozostaje adres wiersza.|Wyznacza zmianę ROW → COL.|Mniej czasu na tASC i dostęp od kolumny.|Adres może zniknąć przed zatrzaśnięciem.|Minimum PHY 25 ns; sprawdź tRCD i tAA.
tASC|Column address setup • przygotowanie kolumny|L|Kolumna musi być stabilna przed CAS↓.|Sprawdza CAS minus COL, minimum 15 ns.|Wymaga szerszego odstępu.|Poniżej minimum PHY bez efektu.|Porównaj z tRCD − tRAH, nie przesuwa samodzielnie CAS.
tCAH|Column address hold • podtrzymanie kolumny|L|Adres kolumny po CAS↓ nie może zmienić się zbyt wcześnie.|Waliduje względem szerokości CAS.|Może wymagać wydłużenia tCAS.|Poluzowanie kontroli nie przesuwa adresu.|Porównaj z katalogiem i tCAS.
tCAS|CAS pulse width • impuls kolumny|P|Czas aktywnego CAS.|Wyznacza CAS↑, kończy także OE na READ.|Więcej czasu do zamknięcia wyjść, mniej do RAS↑.|Może zamknąć okno przed Sample.|Zostaw ≥3 T po próbce i zapas dla tWR.
tRAS|RAS pulse width • otwarcie wiersza|P|Czas aktywnego wiersza.|Wyznacza RAS↑ i izolację translatora.|Wydłuża cykl, sprawdź maksymalny czas z katalogu.|Może przerwać odtworzenie danych.|Po CAS↑ zachowaj ≥3 T i tWR.
tRP|RAS precharge • przygotowanie kolejnego wiersza|P|Odstęp od RAS↑ do następnego RAS↓ w potoku.|Koniec to maksimum tRC i tRAS + max(tRP, Turnaround).|Może zwolnić cykl.|Bez wpływu, jeśli dominuje Turnaround lub tRC.|Sprawdź efekt, nie tylko żądanie; poza strumieniem przerwa może być dłuższa.
tRC|Row cycle time • cykl wiersza|P|Odstęp kolejnych RAS↓ przy gotowej operacji.|Programuje koniec EP z uwzględnieniem precharge.|Mniejsza przepustowość.|Przestaje działać po osiągnięciu dolnego limitu.|Porównaj EP z monitorem RAS. Pauza i retencja dokładają luki.
tWP|Write pulse width • impuls zapisu|L|Minimalna długość impulsu zapisu.|Sprawdza tCAS; WE↓ występuje już 3 T przed RAS.|Może wymagać dłuższego CAS.|Nie przesuwa WE.|Porównaj rzeczywiste nakładanie WE i CAS z kartą układu.
tDS|Data setup • przygotowanie danych|L|Dane muszą być gotowe przed zapisem.|Sprawdza lead + tRCD; FPGA przygotowuje DIN przy przyjęciu operacji.|Zaostrza warunek przed CAS.|Można przeoczyć opóźnienie bufora.|Sprawdź zbocze odniesienia w katalogu i drogę przez U3.
tDH|Data hold • podtrzymanie danych|L|Dane muszą pozostać stabilne po zboczu zapisu.|Sprawdza szerokość CAS, nie ustawia zwolnienia DQ.|Może wymagać dłuższego impulsu.|Słabsza kontrola bez zmiany sygnału.|Sprawdź względem CAS i WE, szczególnie przy imporcie profilu.
tOFF|Output disable • zwalnianie DQ|L|Wyjścia nie przechodzą natychmiast w wysoką impedancję.|Porównuje budżet z EP − RAS↑.|Więcej wymaganego miejsca przed następnym cyklem.|Ryzyko konfliktu przy zmianie kierunku.|Sprawdź Turnaround i opóźnienia translatorów. Hi-Z to stan oczekiwany, nie pomiar.
tWR|Write recovery • zakończenie zapisu|L|Zapas po zapisie przed zamknięciem wiersza.|Sprawdza odstęp CAS↑ → RAS↑.|Może wymagać późniejszego RAS↑.|Możliwe zakłócenie zapisu.|Sprawdź wymagania WCS i RWL producenta; to uproszczona walidacja.
Sample|Sample • moment pobrania DQ|P|FPGA zapamiętuje cztery bity po rozpoczęciu odczytu. To czas od RAS↓, nie klasa pamięci.|Sprawdza maksimum ograniczeń i dodaje budżet toru. W EXP pomija minimum dostępu, nie kolejność zboczy.|Dłużej czekasz na dane, jeśli CAS i OE nadal utrzymują okno.|Możesz pobrać poprzednie dane lub stan przejściowy.|Zacznij od STANDARD. Do poszukiwania granicy użyj charakterystyki i powtórzeń. Nie odejmuj 42 ns.
Offset|Sample offset • przesunięcie próbki|P|Przesunięcie względem pełnego taktu Sample.|Flaga Falling wybiera +½ T przy IDDR, nie dowolny offset.|Zbocze opadające pobiera później.|Zbocze narastające wraca do pełnego taktu.|Sprawdź zapas do CAS↑; nie ma offsetu analogowego.
Turnaround|Bus turnaround • zmiana kierunku|P|Rezerwa między zamknięciem RAS a następnym RAS.|U3 izolowany od RAS↑ do 3 T przed kolejnym RAS↓; DIR zmienia się przy wyłączonym U3.|Może zwiększyć EP.|Grozi zbyt krótką izolacją.|EP − RR ≥ max(ceil(115 ns/T), lead + ceil(40 ns/T) + 1).
Refresh|Refresh interval • odstęp odświeżeń|P|Co ile planowany jest kolejny RAS-only.|Zaokrągla w dół. Termin może czekać na koniec operacji.|Mniej narzutu, ale ryzyko przekroczenia okna.|Więcej cykli odświeżania kosztem testów.|Zostaw 13 230 ns dla profilu domyślnego; 256 odstępów i zapas muszą zmieścić się w oknie.
Window|Refresh window • okno odświeżania|L|Termin odnowienia wszystkich wymaganych wierszy.|Waliduje okres × liczba wierszy z dodatkowym zapasem.|Dopuszcza rzadszy refresh.|Wymaga mniejszego interwału.|Maksimum 4000 µs, a nie 4 ms na wiersz.
Rows|Refresh rows • liczba wierszy|P|Ile kolejnych adresów odnawia kontroler.|Standard wymaga 256.|Dłuższy obieg przy tym samym interwale.|Część wierszy może być pomijana w EXP.|Dla 41464 zostaw 256.
Startup|Startup • start pamięci|P|Oczekiwanie po włączeniu sygnałów sterujących.|Po Stabilization, przed cyklami RAS, zaokrągla do µs.|Późniejszy start.|Ryzyko niegotowej pamięci.|Co najmniej 200 µs, sprawdź też liczbę RAS.
Stabilization|Stabilization • stabilizacja zasilania|P|Zwłoka po włączeniu sterowania DUT.|Czeka przed włączeniem sterowania sygnałami.|Dłuższa inicjalizacja.|Ryzyko niestabilnych poziomów.|Co najmniej 250 µs; brak pomiaru napięcia.
Init|Initialization cycles • cykle inicjalizacji|P|Pierwsze impulsy RAS-only przygotowują pamięć.|Uruchamia po Startup.|Dłuższy początek każdej próby.|Poniżej ośmiu plan odrzucony.|8–255, sprawdź dokumentację konkretnej kości.
SDR|Single data rate • pełny takt|E|Jedno nominalne zbocze na okres.|Sample na narastającym zboczu.|Więcej taktów to późniejszy odczyt.|Mniej taktów to wcześniejsza próbka.|Punkt wyjścia, dostępny bez IDDR.
DDR|Double data rate • dwa zbocza|E|Próbki z obu zboczy dają gęstszą siatkę czasu.|Do porównania wybiera jedno zbocze. Ślad 16×4 wymaga osobnej funkcji firmware.|Dodanie półtaktu opóźnia odczyt.|Usunięcie półtaktu przyspiesza odczyt.|Nie podwaja częstotliwości RAS ani dokładności analogowej.
Half|Half tick • półtakt|E|Połowa okresu zegara PHY.|Dostępny dla Sample przy DDR.|Kolejny krok to T/2 później.|Poprzedni krok to T/2 wcześniej.|Sprawdź rozdzielczość dla zgłoszonego zegara.
Phase|Phase shift • przesunięcie fazowe|E|Położenie zbocza względem początku okresu.|Nie steruje płynnie fazą PLL. Wybiera zbocze IDDR.|Zwiększenie do półtaktu opóźnia Sample.|Powrót do zera przyspiesza Sample.|Nie zakładaj idealnego wypełnienia zegara na pinach.
PLL|PLL frequency • częstotliwość PHY|E|Zegar szybkiej części FPGA z HELLO.|Aplikacja odczytuje MHz, nie przestraja PLL.|Krótszy okres i mniejsze marginesy implementacji.|Dłuższy krok czasu.|189 MHz referencyjnie. Utrata LOCK przerywa pomiar.
Resolution|Time resolution • rozdzielczość|E|Najmniejsza zmiana nominalnej chwili.|T = 1000/MHz ns, dla DQ także T/2 przy DDR.|Większy krok poszerza przedział.|Mniejszy krok zagęszcza punkty.|Dokładność zależy również od jittera, PCB i kalibracji.
Quantization|Quantization • kwantyzacja|E|Przejście z ns na całkowite takty.|Minima w górę, okres refresh w dół, czasy startu do µs.|Nowy takt dopiero na granicy przedziału.|Sąsiednie żądania mogą dawać ten sam plan.|Patrz na efekt i Δ, nie tylko na pole zadane.
Path|Path delay • opóźnienie toru|B|Budżet wyjścia FPGA, bufora, powrotu i setup.|Sumuje cztery pola i narzuca minimum 42 ns.|Może zwiększyć minimum Sample.|Nie obniży budżetu poniżej 42 ns.|Wpisuj wartości uzasadnione kalibracją. Nie są mierzone przez aplikację.
Margin|Timing margin • margines|B|Odstęp od ograniczenia, nie zmierzona droga sygnału.|Dolicza rezerwę do minimum 42 ns dla całego toru.|Późniejsze minimum, mniej zapasu do CAS↑.|Może ujawnić przejścia DQ.|Porównaj minimum z Sample i CAS↑, nie odejmuj od wyniku.
Kalibracja|Calibration • kalibracja oscyloskopem|B|Powiązanie planu ze zboczami przy podstawce.|Flaga jedynie opisuje pochodzenie wpisanych opóźnień.|Większe oszacowanie zwiększa wymagany budżet.|Mniejsze może ukryć opóźnienie.|Porównaj RAS, CAS i DQ z triggerem, uwzględnij potok i sondy. Bez pomiaru pozostaw flagę wyłączoną.
""";
    const string Algorithms = """
Presence|Sprawdzam odpowiedź DQ przed testem. Próba nadpisuje także adresy poza zakresem.|Sześć serii: zapis czterech narożników, potem ich odczyt. Wzorzec zależy od narożnika.|0000, 00FF, FF00, FFFF: 24 W + 24 R.|Stały odczyt, nieruchomy bit lub niespójność; nie dowodzi fizycznej obecności.|Data bus i kontrola podstawki
All zeros|Zapisuję zera i szukam bitów, które pozostają wysokie.|↑W0, ↑R0.|00:0, 01:0, 02:0.|Stuck-at-1; nie sprawdza zapisu jedynki.|All ones
All ones|Zapisuję jedynki i szukam bitów, które pozostają niskie.|↑WF, ↑RF.|00:F, 01:F, 02:F.|Stuck-at-0; nie sprawdza zera.|All zeros
Checkerboard|Przeplatam słowa 0101 i 1010 według parzystości wiersza XOR kolumny.|↑W, ↑R całej szachownicy.|0000:5, 0001:A; 0100:A, 0101:5.|Zależności wzorca i poprzednie dane; sąsiedztwo jest logiczne.|Inverse checkerboard
Inverse checkerboard|Odwracam oba kolory szachownicy i sprawdzam odczyt.|↑W, ↑R z odwróconą parzystością.|0000:A, 0001:5; 0100:5, 0101:A.|Asymetria bitów; nie wykrywa każdego aliasu.|Address bus
Walking ones|Sprawdzam, czy każda linia może być wysoka przy pozostałych niskich.|Dla 1,2,4,8: cały W, cały R.|Adresy 0 i 1 dostają najpierw 0001, potem 0010.|Zwarcia i stuck-at-0; nie rozróżnia toru od DUT.|Walking zeros
Walking zeros|Sprawdzam pojedyncze zero na tle jedynek.|Dla E,D,B,7: cały W, cały R.|0:E, 1:E; potem 0:D, 1:D.|Zwarcia i stuck-at-1; brak rozróżnienia położenia fizycznego.|Walking ones
Data bus|Sprawdzam każdą linię DQ niezależnie w obu polaryzacjach.|Walking ones, następnie walking zeros na całym zakresie.|0 i 1: kolejno 1,2,4,8,E,D,B,7.|Uszkodzenie DQ lub translatora, nie izoluje adresowania.|Address bus
Address bus|Zapisuję fragmenty adresu jako dane i szukam aliasów.|W i R dla półbajtów 3:0, 7:4, 11:8, 15:12.|0000 i 0100 różnią się w trzeciej parze: 0 i 1.|Wspólny dekoder lub linia adresu; błąd DQ może go naśladować.|Data bus i XOR
XOR|Zmieniam adres o 0x9E37 i porównuję dane zależne od adresu.|Dla 5,A,3,C,6,9,F,0: cały W, opcjonalna przerwa, cały R. Dane = XOR czterech półbajtów i maski.|0000 → 9E37 → 3C6E modulo 65536. Nieparzysty krok odwiedza każde słowo.|Ujawnia zależność od kolejności. Skrócony zakres jest liniowy, pojedyncza kolumna ma krok 256.|March C-
MATS+|Zmieniam stan słowa po odczycie, następnie wracam w odwrotnym kierunku.|↑W0; ↑(R0 W1); ↓(R1 W0).|0,1,2: zera; 0,1,2: sprawdź i ustaw F; 2,1,0: sprawdź i wyzeruj.|Przejścia i adresowanie; brak końcowej kontroli zera.|MATS++
MATS++|Po wyzerowaniu natychmiast odczytuję to samo słowo.|↑W0; ↑(R0 W1); ↓(R1 W0 R0).|Dla 2,1,0 wykonaj osobno RF W0 R0.|Szybkie przejście F→0; nie zastępuje testu retencji.|March X
March X|Sprawdzam również zera po powrocie przez cały zakres.|↑W0; ↑(R0 W1); ↓(R1 W0); ↑R0.|Po zerowaniu 2,1,0 czytaj 0,1,2.|Przejścia i sprzężenia; nie każda kombinacja danych.|March C-
March C-|Sprawdzam oba kierunki i obie polaryzacje zmian danych.|↑W0; ↑(R0 W1); ↑(R1 W0); ↓(R0 W1); ↓(R1 W0); ↑R0.|Najpierw 0,1,2; potem 2,1,0. W parze R/W adres się nie zmienia.|Sprzężenia i przejścia, bez gwarancji wykrycia wszystkich wad DRAM.|PRBS
PRBS|Porównuję deterministyczny ciąg pseudolosowy z zapisem.|W i R od tego samego niezerowego seed; bity 3:0, lewo, sprzężenie 15⊕13⊕12⊕10.|Seed 0001: adresy 0,1,2 → 1,2,4.|Zależności od wzorca; identyczny seed powtarza ciąg.|Zmień seed w TEST
Retention|Zapisuję wiersz, czekam bez odświeżania i sprawdzam dane.|Rosnąco W fragmentu, przerwa 1–1000 ms, R, kolejny wiersz.|00FE,00FF → przerwa → sprawdzenie; potem wiersz 01.|Pierwszy RAS odtwarza wiersz. Upływ ładunku zależy od temperatury i stanów sąsiadów. 256 przerw mnoży czas.|Wzorzec A zamiast 5
Burn-in|Powtarzam wybrane algorytmy i obserwuję przyrost błędów.|Asystent zleca skończone etapy z PC; zestaw BURN_IN w TEST zapętla Extended w FPGA.|Checkerboard i PRBS: 2+2 operacje na słowo w przebiegu.|Ujawnia niestabilność; brak pomiaru temperatury. Utrata łączności nie gwarantuje STOP.|Powtórz po ostygnięciu
""";
    const string Manual = """
Metryka|Metryka egzemplarza|To opis badanego układu, nie automatyczna identyfikacja.|Date code przepisz z obudowy, ID dobierz jednoznacznie. Zachowaj serię pozostawia producenta, klasę i oznaczenie; numerowanie zwiększa końcówkę DRAM-nnn. Nowa kość nie odłącza zasilania. Formularze TEST i asystenta są niezależne.|6|Profil,Historia
Sterowanie|Przebiegi i zatrzymywanie|Przebieg obejmuje całą listę testów. STOP wycofuje kolejne etapy, nie odcina natychmiast zasilania.|Pauza podtrzymuje refresh. Nie jest możliwa w retencji ani przerwie XOR. Limit błędów w TEST dotyczy odczytów, zero oznacza kontynuację. W asystencie zatrzymywanie po błędzie dotyczy końca etapu.|0|Burn-in,Presence
Zestawy|Gotowe zestawy|QUICK w TEST to tylko Checkerboard. Szybki test asystenta zawiera więcej wzorców.|CLASSIC_V1 = XOR i MATS+. STANDARD dodaje March C-. EXTENDED obejmuje ID 1–14, BURN_IN powtarza go. CUSTOM wykonuje zaznaczoną kolejność. LEGACY_STRESS wyłącza refresh. CHARACTERIZATION używa Checkerboard.|0|XOR,MATS+,March C-,Burn-in
Start|Pierwsze kroki|Wybierz scenariusz, sprawdź oznaczenie i plan przed startem.|Nieznana klasa → profil 150 ns, nie gwarancja obsługi wolniejszych kości. Metryka jest opcjonalna. Test nadpisuje zawartość. Nowa kość czyści opis, nie steruje zasilaniem. Przycisk STOP anuluje dalsze etapy.|6|Presence,Profil,FAQ
DRAM|Jak działa 41464|Bit przechowuje ładunek, który z czasem ucieka.|Wzmacniacze odczytują i odtwarzają wiersz. Dlatego nawet odczyt jednej kolumny wpływa na retencję całego wiersza. Uruchom lekcję, by zobaczyć sygnały.|6|Organizacja,Sygnały,Cykle
Organizacja|Organizacja 65536 × 4|65 536 słów po cztery bity, czyli 32 KiB.|Wiersz 41 i kolumna B7 w HEX dają adres 41B7. Maska F porównuje wszystkie cztery bity; zapis zawsze obejmuje pełne słowo.|0|Adresowanie,Mapa,DQ
Adresowanie|Adresowanie multipleksowane|Te same osiem linii przenosi wiersz i kolumnę.|RAS zatrzaskuje wysoki bajt, potem adres zmienia się na niski bajt dla CAS. Linie fizyczne są wspólne, więc problem jednej z nich może wpływać na obie osie.|1|tRAH,tASC,tRCD
Cykle|Odczyt, zapis i odświeżanie|READ porównuje DQ, WRITE podaje dane, REFRESH odnawia wiersz.|W READ CAS i OE są równoczesne. W WRITE WE jest aktywne wcześniej. RAS-only nie włącza CAS ani translatora danych.|1|Sygnały,Refresh,Sample
Sygnały|Sygnały RAS, CAS, WE, OE|Niski poziom oznacza aktywny sygnał.|RAS wybiera wiersz, CAS kolumnę, WE zapis, OE wyjścia. Diagram: mięta to plan, zielony pas to przewidywane okno, fiolet to Sample, niebieski wymiar to limit. Analizator pokazuje osobny ślad cyfrowy lub model DEMO.|1|tRAS,tCAS,tOE,DDR|wiersz row column
DQ|Magistrala DQ • histogram|DQ0–3 to bity słowa. Oczekiwano XOR odczytano wskazuje różne bity.|Y: linia, X: liczba niezgodności względem maksimum. Koralowy słupek to błędy bitu, nie adresy. 5 XOR A = F daje cztery. Dominacja jednej linii przy wielu wzorcach sugeruje DQ lub styk. Brak danych nie jest zerem.|0|Data bus,Mapa
Profil|Klasy szybkości pamięci|Deklaracja nie jest wynikiem pomiaru. Klasa to punkt wyjścia dla budżetu.|Fujitsu MB81464-12/-15: tRAC 120/150 ns, tCAC 60/75 ns. Hitachi HM50464 występuje także w klasie 200 ns, poza profilami. TI TMS4464-12 ma cykl min. 220 ns. Profile ogólne nie zastępują kart producenta.|0|Sample,tRAC,tCAC,Path|szybkość speed
Retencja|Retencja danych • wykres|X: nominalna przerwa w ms, Y: błędne odczyty. Punkt to próba wierszowa.|4 ms to okno 256 odświeżeń, nie odstęp kolejnych poleceń. Przy 64 ms ładunek może uciec nawet w sprawnej kości. Wyższa temperatura zwykle zwiększa upływ. Wzorzec zmienia oddziaływanie sąsiadów. Mięta: w progu, czerwień: ponad. Pierwszy FAIL i poprzedni PASS ograniczają przedział; brak punktu niczego nie dowodzi.|2|Retention,Refresh,Window|odświeżanie
Charakterystyka|Charakterystyka szybkości|X: efektywny czas w ns, Y: liczba błędów lub drugi czas w ns.|Punkt to próba po kwantyzacji. Mięta PASS w progu, koral FAIL poza progiem, bursztyn MARGINAL przy rozbieżności lub izolowanym PASS. Szary: nieważny lub niepełny, brak: nie badano. W 2D porównuj granicę osobno dla każdego Y. Wyspy PASS wymagają powtórzeń, nie interpolacji.|3|Sample,Quantization,DDR|szybkość mapa 2D sweep
Mapa|Interpretacja map pamięci|X = kolumna, Y = wiersz. Jedna komórka to słowo 4-bitowe.|Adres HEX = Y × 100h + X. 256 × 256 słów. Grafit: brak lub filtr, turkus: sprawdzono, mięta: teraz, pomarańcz: błąd, koral: powtórzenie, fiolet: retencja, róż: ≥1 przy utracie rekordów. Pas poziomy sugeruje wiersz, pionowy kolumnę. Mapa OR raportu liczy trafienia w różnych etapach, nie fizyczne komórki.|0|DQ,Wyniki,Address bus
Wyniki|Interpretacja błędów|Oddziel niezgodność danych od przyczyny. Sprawdź Presence, zakres, PLL i kompletność.|Powtarzalny adres wzmacnia podejrzenie, ale nie wyklucza toru. FAULT nie ocenia kości. Wykres raportu: X = Sample, przerwa lub czas PC, Y = błędne odczyty etapu. Kolor identyfikuje serię lub przekrój CAS. Brak pełnego punktu to brak danych. Rosnący trend sprawdź w powtórzeniu.|6|Mapa,DQ,FAQ
FPGA|Możliwości i ograniczenia FPGA|Monitor cyfrowy nie obserwuje analogowych poziomów na podstawce.|Ślad obejmuje 16 półpróbek jednego odczytu. Pierwsza zgodna próbka może być resztkowa. Seria trzech to wskazówka; wiele zmian oznacza niejednoznaczność. Dostępność według capabilities.|5|PLL,DDR,Trigger
U3|Translatory poziomów|FPGA i pamięć pracują w różnych domenach napięć.|Bufory dodają opóźnienie. Kierunek DIR wolno zmieniać przy odłączonym U3. Brak gwarancji amplitudy z samej symulacji.|1|Turnaround,Path,Kalibracja
Trigger|Obsługa triggera|Wyzwalanie jest znacznikiem zdarzenia, nie dokładnym obrazem pinu DRAM.|Szerokość w taktach PHY. RAS, CAS i DATA_SAMPLE wychodzą po trzech taktach i drodze do pinu. ERROR później, po porównaniu. Użyj pretriggera.|5|Kalibracja,PLL
DTP|Komunikacja i protokół DTP|Połączenie wymaga świadomego wyboru portu. DEMO nie korzysta z COM.|115200 8N1, HELLO zgłasza zegar i firmware. Run ID identyfikuje test w ramach pracy urządzenia. Po rozłączeniu nie zakładaj wyłączenia DUT. Bazy DEMO i pomiarów są osobne.|5|FPGA,Problemy
Problemy|Rozwiązywanie problemów|Zacznij od statusu LOCK i Presence, potem profilu i licznika drops.|Po utracie PLL nie wznawiaj starej serii. Po utracie komunikacji stan sterowania jest nieznany. Drops oznacza niepełną listę rekordów, niekoniecznie niepełną bitmapę. Porównuj te same warunki i wersje.|5|DTP,Presence,FAQ
FAQ|FAQ • pytania praktyczne|Czy 80 ns w TEST oznacza odczyt po 80 ns? Nie. Sample 83 ns może wyprzedzać okno mimo PASS profilu 80 ns.|120 ns działa szybciej? Katalog podaje granice, nie typowy czas. Utrata po 100 ms? Poza oknem 4 ms nie dowodzi wady. Więcej bitów niż adresów? Cztery bity i powtórzenia. Prawie cała mapa? Sprawdź tor, OE i Sample. Przemalowana pamięć? Tester nie potwierdzi autentyczności ani klasy. Raz PASS, raz FAIL? Sprawdź styki i margines. Jedna DQ? Porównaj walking. Krótsze czasy mogą naruszyć setup. DEMO oblicza model, nie mierzy. DDR daje półtakty, ale dokładność zależy od drogi sygnału.|6|Profil,DQ,Resolution,Retencja
Historia|Historia i raporty|Wybierz zapisany Run ID lub serię asystenta.|Przywrócenie ustawień nie uruchamia testu. Raporty grupują wiele Run ID. Porównuj ten sam profil, zakres, liczbę prób i kalibrację. W DEMO nie mieszaj scenariuszy z pomiarami.|4|Wyniki,DTP
""";
}
