# Sekwencje diagnostyczne

**2.1:** przed algorytmem domyślnie wykonywane jest dodatkowe 24 W + 24 R pod 0000, 00FF, FF00 i FFFF, również poza zakresem. Nie wliczać ich do N, liczników błędów i pokrycia. [Diagnostyka](V2_0_1_AUDIT_FIXES.md) i [odpowiedzialność potoku](V2_1_ARCHITECTURE.md).

N to liczba wybranych słów, 1 oznacza 1111. Odczyty sprawdzają tylko bity w masce DQ; zapisy są zawsze pełnymi słowami. Wszystkie testy są destrukcyjne. [Wspólny silnik](../fpga20kprimer/src/sequence_engine.sv) zmienia adres dopiero po ostatniej operacji elementu March.

| Test | Kolejność domyślna | Koszt |
|---|---|---|
| XOR | dla 5,A,3,C,6,9,F,0: cały W, ewentualnie przerwa, cały R |16N|
| MATS+ | ↑W0; ↑(R0 W1); ↓(R1 W0) |5N|
| MATS++ | ↑W0; ↑(R0 W1); ↓(R1 W0 R0) |6N|
| March X | ↑W0; ↑(R0 W1); ↓(R1 W0); ↑R0 |6N|
| March C− | ↑W0; ↑(R0 W1); ↑(R1 W0); ↓(R0 W1); ↓(R1 W0); ↑R0 |10N|
| 0, F, checker, inverse | W, R; szachownica 5/A zależnie od XOR parzystości wiersza i kolumny |2N każdy|
| walking ones / zeros | W, R dla czterech przesunięć 1 albo negacji |8N każdy|
| address bus | W, R dla każdego z czterech półbajtów adresu. Alias różniący się dowolnym bitem daje różny wzór w co najmniej jednej fazie pełnego testu |8N|
| data bus | oba walking w kolejności, na wybranym zakresie |16N|
| PRBS | W, R od identycznego niezerowego seed; wyjście bity 3:0, przesunięcie w lewo i sprzężenie 15⊕13⊕12⊕10 |2N|
| retention | [oddzielnie dla wiersza](RETENTION.md) |2N|

XOR = cztery półbajty adresu XOR maska. Dla pełnego zakresu adres startowy 0, dodawanie 9E37 modulo 65536, ostatni 61C9. Krok nieparzysty jest względnie pierwszy z 2¹⁶. [Test](../fpga20kprimer/sim/sequence_tb.sv) porównuje każdy adres z mnożeniem, wykrywa duplikaty oraz sprawdza długość. Ograniczony zakres odwiedzany liniowo, kolumna krokiem 256. Reverse odwraca kierunki, nie jest wtedy oryginalną sekwencją V1. Rząd = wysoki bajt. Pętla jednej komórki: first=last i continuous.

Classic = XOR + MATS+ (21N); Standard dodatkowo C− (31N); Extended = Classic, następnie ID 3…14 (93N); Burn-in zapętla Extended. Quick i Characterization korzystają z checker. Legacy Stress wyłącza refresh, więc nie klasyfikuje układu względem katalogu. Złożone niestandardowe kolejności są seriami hosta. Limit 0 oznacza kontynuację po błędzie, nie liczbę przebiegów. Liczba przebiegów na łączu to wartość UI minus 1, bit continuous jest niezależny.

Definicje: [van de Goor, Using March Tests to Test SRAMs](https://repository.tudelft.nl/file/File_37b4c3dd-5fc6-40f9-8c41-1996d4c26761), [tabela March X i C−](https://pld.ttu.ee/~raiub/BOOK_content/Section_2/Ch22_gramatova/memory_chapter_final.pdf#page=6), [przykład MATS++](https://radspc.ies.umontpellier.fr/dilillo/downloads/Course_memory_test.pdf#page=12). Operacje są zaadaptowane do słowa x4. Nie przenosimy automatycznie twierdzeń o pokryciu usterek SRAM na rzeczywisty DRAM.
