# Odświeżanie i retencja

**STANDARD/CLASSIC.** Licznik w domenie 27 MHz odejmuje MULT taktów PHY na okres; gdy termin wypada wewnątrz operacji, następny slot dostaje RAS-only. Ujemna reszta (bit 16) przenosi spóźnienie do następnego okresu; nie dodajemy czasu operacji do każdego interwału. Walidator wymaga 256 wierszy poza eksperymentem, co najmniej 500 taktów interwału i rows × interval + max(320, 2 × EP + 40) ≤ okno_us × MHz, maks. 4 ms. Rezerwa pokrywa najdłuższy slot (lead 32, koniec 240, synchronizacja i powrót); watchdog zaległości powyżej ok. 310 taktów powoduje FAULT zamiast PASS. Kontroler nie mierzy faktycznych impulsów w podstawce. Pauza zwykła podtrzymuje odświeżanie, także przy braku transmisji.

**Legacy 4 ms.** Po pełnym zapisie XOR timer zatrzymuje nowe operacje na 108000 taktów 27 MHz, także refresh. To nie jest pomiar retencji komórki. Po przerwie normalny harmonogram wraca; rzeczywisty odstęp może przekroczyć 4 ms. LEGACY_STRESS bez dodatkowego refresh jest testem pozakatalogowym nawet bez tej przerwy.

**Retencja wierszowa, ID 15.** Wyłącznie rosnąco. Najpierw zapis wybranego fragmentu jednego wiersza, potem 1…1000 ms bez innych dostępów, pierwszy odczyt tego samego fragmentu i reszta wiersza. Kolejny wiersz jest zapisywany dopiero po sprawdzeniu poprzedniego. Dla kolumny jeden punkt na wiersz. RAS pierwszego odczytu odtwarza wiersz; późniejsze CAS nie przedłużają jego badanej przerwy. Nie rozróżnia to słabego wzmacniacza od uszkodzenia pojedynczego kondensatora.

Mierzalne okno to Δ(RAS↓ ostatniego zapisu, RAS↓ pierwszego odczytu), nie samo ustawienie timera: dolicza się koniec cyklu, synchronizację ack, przejście fazy i następną komendę. [Testbench](../fpga20kprimer/sim/controller_tb.sv) mierzy oba zbocza: przy [5,9,38,42,45,67,8,1], 189 MHz, nominalnie 5 ms, dwa kolejne wiersze po 5 000 760 ns (zaokrąglenie symulatora, nie pomiar). Inny harmonogram wymaga ponownego wyznaczenia narzutu. DTP 1.2 przekazuje parę znaczników najdłuższej przerwy (nie każdej). Monitor mierzy zbocza cyfrowe, nie analogowe. Do kalibracji użyć triggera RAS_ASSERT. PAUSE jest odrzucane przy ID 15 lub fladze przerwy XOR. STOP unieważnia punkt.

[Serie](../application/src/Core/Sweeps.cs) są sterowane z hosta: do 1024 kombinacji, krok liniowy lub mnożnik >1, czas zaokrąglany do całych ms. Punkt zaliczony wymaga ukończenia i liczby błędów ≤ próg; recheck ponawia najmniejszy zaliczony punkt na danej linii. Oceniać także mapy, DQ i powtarzalność. 1 s na każdy z 256 wierszy to co najmniej 256 s na przebieg, niezależnie od skróconej prezentacji DEMO.

## Macierz 2.1 — Icarus, 189 MHz, 1 ms, plan [5,9,38,41,44,66,8,0]

Czasy absolutne obu RAS↓ w symulacji w ns. Przebiegi 1–2: FD…102, wzorzec 5. Następnie FE97 i FF97, kolumna 97, wzorzec A. Na końcu FFFF, wzorzec 0. Ostatnie trzy cyfry różnicy to narzut względem 1 000 000 ns.

```text
retention row 00: RAS 2429036 -> 3429695 ns; gap 1000659 ns, overhead 659 ns
retention row 01: RAS 3432838 -> 4433497 ns; gap 1000659 ns, overhead 659 ns
retention row 00: RAS 4436646 -> 5437300 ns; gap 1000654 ns, overhead 654 ns
retention row 01: RAS 5440449 -> 6441102 ns; gap 1000653 ns, overhead 653 ns
retention row fe: RAS 8871130 -> 9871784 ns; gap 1000654 ns, overhead 654 ns
retention row ff: RAS 9872414 -> 10873073 ns; gap 1000659 ns, overhead 659 ns
retention row ff: RAS 13301836 -> 14302495 ns; gap 1000659 ns, overhead 659 ns
```
