# Przyszłe programowanie — procedura nieaktywna

**2.1:** żaden obraz nie jest zakwalifikowany sprzętowo. Dawne identyfikatory 2.0 nie odpowiadają [obecnym raportom](V2_1_TIMING_OPTIMIZATION.md). Procedura pozostaje nieaktywna.

Nie wykonano enumeracji JTAG ani żadnego zapisu na urządzeniu. Zbudowanie .fs nie jest poleceniem programowania. [Dry-run](../tools/target_check.py) używa wyłącznie obiektów w pamięci, fikcyjnych ścieżek, VID/PID i IDCODE. Nie ma backendu wysyłającego polecenia. Test: `python tools/target_check.py`.

## Wymagania dla przyszłego backendu, po odrębnej decyzji

1. Odczytać **wszystkie** urządzenia obsługiwane przez konkretne narzędzie, zanotować VID/PID, numery seryjne, lokalizacje i pełne ścieżki USB. Wskazać fizycznie konkretny egzemplarz RV Debugger Plus i Primer 20K. Nie korzystać z pozycji na liście, ostatniego COM ani samej nazwy.
2. Wymagać selektora wiążącego identyfikację z pojedynczym uchwytem programatora. Przy nieunikalnym numerze seryjnym lub jego braku potrzebna jest jednoznaczna ścieżka USB. Gdy API nie obsługuje selekcji i istnieje ryzyko pomyłki, **zablokować**. Nie przechodzić automatycznie do innego adaptera.
3. Zweryfikować łańcuch JTAG, kolejność i IDCODE wszystkich TAP zgodnie z dokumentacją prawdziwego układu, wariant GW2A-LV18PG256C8/I7 C, Primer Lite Dock i PCB 1.1. Identyczny IDCODE na dwóch płytkach nie identyfikuje egzemplarza. Nie używać fikcyjnego kodu z dry-run.
4. Porównać docelowy układ, rewizję, źródła, CST, SDC, tryb programu i SHA-256 .fs z zatwierdzonym raportem, wymagając dodatnich marginesów. Wyświetlić operatorowi podsumowanie i cel. Tuż przed zapisem powtórzyć identyfikację na tym samym uchwycie; przerwać po zmianie, błędzie lub hotplug. Zapisać protokół z identyfikatorami, hashem, czasem i wynikiem weryfikacji.
5. Domyślna przyszła próba **SRAM**: ulotna, po zaniku zasilania może ponownie załadować się inny obraz z FLASH. **FLASH**: trwała zmiana rozruchu, wymaga osobnego zatwierdzenia, kopii, zgodnego algorytmu pamięci, procedury odzyskania oraz weryfikacji po zimnym starcie. Nie przełączać trybu po nieudanej próbie SRAM. BL616 poza zakresem.
