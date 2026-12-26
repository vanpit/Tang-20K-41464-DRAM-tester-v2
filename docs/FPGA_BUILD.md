# Kompilacja Primer 20K (offline)

**2.1:** użyj `python fpga20kprimer/scripts/experiment.py nowa-etykieta 189 216 243 270` z nieużywaną nazwą. Warianty w build/MHz-etykieta i reports/etykieta. [Wyniki release](V2_1_TIMING_OPTIMIZATION.md). Nie myl z historycznym katalogiem bez etykiety, który zwykłe build.py może zastąpić. Poniższe polecenia podstawowe opisują ten starszy sposób pracy.

Projekt [PrimerV2.gprj](../fpga20kprimer/PrimerV2.gprj) jest zapisany przez
Gowin Education V1.9.11.03, target GW2A-LV18PG256C8/I7, rewizja **C**
(gw2a18c-011), top `top`. Nie zastępuj układu inną wersją. Zachowaj
[opcje projektu](../fpga20kprimer/impl/PrimerV2_process_config.json):
SystemVerilog 2017, include path src, READY i DONE jako GPIO zgodnie z V1,
raport tekstowy STA. To jedyny plik konfiguracji w impl objęty kontrolą wersji.
W IDE użyj syntezy i Place & Route, **nie** Programmer.

Z katalogu repozytorium (Python 3.10+):

```powershell
python fpga20kprimer/scripts/build.py
python fpga20kprimer/scripts/build.py --mhz 108 135 162 189 216 243 270 --jobs 3
python fpga20kprimer/scripts/build.py --analyze --mhz 108 135 162 189 216 243 270
```

Skrypt szuka programu gw_sh przez zmienną procesu GW_SH, PATH lub typową
lokalizację C:/Gowin/*/IDE/bin/gw_sh.exe. Przy kilku instalacjach ustaw
`$env:GW_SH` w bieżącej sesji na pełną ścieżkę wersji Education. Nie zmieniaj
systemowego PATH. Nie są potrzebne programatory, sterowniki USB ani COM.

[build.py](../fpga20kprimer/scripts/build.py) tworzy w build/&lt;MHz&gt; kopię
źródeł, jednocześnie zmieniając parametr MULT w top, FBDIV_SEL i ODIV_SEL
w IP i mnożnik w SDC. Nie modyfikuje przy tym projektu bazowego. Każdy wariant
używa własnego katalogu; nie uruchamiaj dwóch kompilacji tej samej częstotliwości
jednocześnie. [build.tcl](../fpga20kprimer/scripts/build.tcl) wykonuje wyłącznie
syntezę, implementację i generowanie plików. Tryb --analyze nie uruchamia Gowin.
Ścieżki względem fpga20kprimer/:

- build/&lt;MHz&gt;/build.log — log syntezy i implementacji;
- build/&lt;MHz&gt;/impl/pnr/dram_v2.tr — STA, dram_v2.rpt.txt — zasoby, dram_v2.pin.html — piny;
- build/&lt;MHz&gt;/impl/pnr/dram_v2.fs — **lokalny** bitstream, nie dodawaj do Git;
- [reports](../fpga20kprimer/reports) — zwięzłe wyniki wraz z SHA-256 źródeł
  z katalogu wariantu i bitstreamu. Suma jest identyfikatorem konkretnej
  kompilacji, nie gwarancją identyczności po ponownym generowaniu.

Błąd zwracany przez skrypt po macierzy z naruszeniami STA jest celowy.
Gowin generuje .fs również przy ujemnym slacku! Wynik internal_ok dotyczy
tylko sprawdzonych ścieżek wewnętrznych. Bez budżetów I/O i pomiarów nie
jest kryterium zgodności elektrycznej z DRAM. Zobacz
[analizę](TIMING_ANALYSIS.md) i [procedurę bezpieczeństwa](SAFE_PROGRAMMING.md).
