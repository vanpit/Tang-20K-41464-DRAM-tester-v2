# Benchmark 65 536 × 4 — V2.1.0

**Classic, profil autonomiczny 189 MHz, ten sam plan [5,10,40,43,46,69,8,0]**: 851,313444 ms w V2.0, 851,340148 ms w V2.0.1, **519,371148 ms** w V2.1.0. To +63,91% operacji/s względem V2.0, −38,99% czasu. Liczby pochodzą z symulacji Verilatora, nie z płytki ani ze stopera hosta. 720896 W + 655360 R, 38743 refresh zamiast 63641. Okres bez refresh 365,079 ns zamiast 592,593 ns. Próbka 211,640 ns, RAS high 121,693 ns zamiast 349,206 ns.

## Profile aplikacji, 189 MHz

[Surowe A](../fpga20kprimer/reports/v201-bench.txt) i [B](../fpga20kprimer/reports/release-bench.txt). W każdej parze ten sam wektor TIMINGS, algorytm, zakres, refresh co 2500 T i rozruch 250+200 µs. Domyślna konfiguracja autonomiczna powyżej jest inna. C++ obserwuje piny kontrolera. WW/WR/RW/RR podają liczność/min/średnią/max w taktach między kolejnymi dostępami danych danej pary (wliczają wstawki refresh); RC/RP dotyczą wszystkich RAS w RUN. Pole op_ns w logu jest **pierwszym odstępem CAS**, nie średnią przebiegu.

|klasa ns|RC A min–max ns|RP A min–max ns|RC B min=śr=max ns|RP B ns|RCD ns|RAS low ns|CAS low ns|sample ns|do CAS↑ ns|init µs|Presence µs|
|---|---:|---:|---:|---:|---:|---:|---:|---:|---:|---:|---:|
|80|481.481–518.519|317.460–354.497|280.423|116.402|47.619|164.021|100.529|132.275|15.873|4.148|24.534|
|100|481.481–518.519|306.878–343.915|291.005|116.402|47.619|174.603|111.111|142.857|15.873|4.148|24.545|
|120|518.519–555.556|322.751–359.788|312.169|116.402|47.619|195.767|132.275|164.021|15.873|4.444|26.307|
|150|555.556–592.593|328.042–365.079|343.915|116.402|47.619|227.513|164.021|195.767|15.873|4.741|28.079|

Zapas 3 T do CAS↑ jest cyfrowy, nie miarą rzeczywistej ważności DQ. Minimalna rezerwa modelu dostępu 42 ns pozostaje w planie. We wszystkich 24 przypadkach B każde RC i RP było równe planowi, także na zmianie fazy i kierunku. Koszt dodatkowy bez refresh: 0 T. Każde RAS-only zajmuje jeden RC, bez CAS. Zmiana fazy z wstawką może więc kosztować 2 RC między operacjami danych (np. WR w ciągu 120 ns). Tabela niżej: średnia odstępów między operacjami danych z refresh; M/s dla części testowej od pierwszego RAS do terminalnego wyniku z wygaszeniem wyjść. Zysk = (czas całkowity A / B − 1) × 100%.

|ns|algorytm|A razem ms|B razem ms|B test ms|B min/śr/max ns|M/s|refresh B|koszt REF ms|max wiersza µs|zysk|
|---|---|---:|---:|---:|---:|---:|---:|---:|---:|---:|
|80|W potem R|72.765|39.980|37.552|280.423/286.495/560.847|3.490|2838|0.796|3386.392|82.00%|
|80|XOR ×8|565.122|302.842|300.415|280.423/286.497/560.847|3.490|22711|6.369|241.725|86.61%|
|80|MATS+|178.270|96.307|93.880|280.423/286.497/560.847|3.490|7097|1.990|3386.392|85.10%|
|80|March C−|354.112|190.187|187.759|280.423/286.497/560.847|3.490|14194|3.980|3386.392|86.19%|
|80|Classic|740.964|396.721|394.294|280.423/286.497/560.847|3.490|29808|8.359|3386.392|86.77%|
|80|Standard|1092.648|584.480|582.053|280.423/286.497/560.847|3.490|44003|12.339|3386.392|86.94%|
|100|W potem R|72.765|41.429|39.001|291.005/297.550/582.011|3.361|2948|0.858|3386.429|75.64%|
|100|XOR ×8|565.122|314.433|312.006|291.005/297.551/582.011|3.361|23587|6.864|250.847|79.73%|
|100|MATS+|178.270|99.930|97.502|291.005/297.551/582.011|3.361|7371|2.145|3386.429|78.40%|
|100|March C−|354.112|197.431|195.004|291.005/297.551/582.011|3.361|14742|4.290|3386.429|79.36%|
|100|Classic|740.964|411.935|409.507|291.005/297.551/582.011|3.361|30958|9.009|3386.429|79.87%|
|100|Standard|1092.648|606.938|604.511|291.005/297.551/582.011|3.361|45700|13.299|3386.429|80.03%|
|120|W potem R|78.009|44.334|41.906|312.169/319.714/624.339|3.128|3168|0.989|3386.413|75.96%|
|120|XOR ×8|607.083|337.673|335.246|312.169/319.714/624.339|3.128|25344|7.912|269.714|79.78%|
|120|MATS+|191.382|107.192|104.765|312.169/319.714/624.339|3.128|7920|2.472|3386.413|78.54%|
|120|March C−|380.337|211.956|209.529|312.169/319.714/624.339|3.128|15840|4.945|3386.413|79.44%|
|120|Classic|796.038|442.437|440.010|312.169/319.714/624.339|3.128|33264|10.384|3386.413|79.92%|
|120|Standard|1173.947|651.965|649.538|312.169/319.714/624.339|3.128|49104|15.329|3386.413|80.06%|
|150|W potem R|83.277|48.709|46.281|343.915/353.094/687.831|2.832|3498|1.203|3386.534|70.97%|
|150|XOR ×8|649.218|372.676|370.248|343.915/353.096/687.831|2.832|27990|9.626|297.831|74.20%|
|150|MATS+|204.550|118.131|115.703|343.915/353.096/687.831|2.832|8747|3.008|3386.534|73.16%|
|150|March C−|406.671|233.833|231.406|343.915/353.096/687.831|2.832|17494|6.016|3386.534|73.92%|
|150|Classic|851.340|488.378|485.951|343.915/353.096/687.831|2.832|36737|12.634|3386.534|74.32%|
|150|Standard|1255.583|719.783|717.356|343.915/353.096/687.831|2.832|54231|18.651|3386.534|74.44%|

## Koszty poza operacjami

- START w takcie 70. Pierwszy RAS inicjalizacji w B przy 85168; od START 450,254 µs z narzutem sterowania. Z tego stabilizacja 250 µs i oczekiwanie po włączeniu buforów 200 µs. Init w tabeli: od pierwszego z ośmiu RAS-only do pierwszego RAS Presence. Presence: od pierwszego RAS zapisu do ostatniego RAS↑ odczytu (48 operacji, kolejne wyciszenie i oczekiwanie na mapę nie są częścią tego okna).
- Zerowanie 65536/27 = 2427,259 µs odbywa się **równolegle**. W B pierwszy RAS testu przy 458856, zatem 2427,439 µs od START; nie sumować tego po raz drugi z rozruchem i Presence. Dla A pierwszy RAS przy 458849. Przy autonomicznym 2500+250 µs wąskim gardłem jest zasilanie, nie mapa.
- UART nie jest na drodze wykonywania testu. Szacunek 115200 8N1: sama mapa 32768 B ≥2,844 s; 512 zapytań po 14 B i odpowiedzi po 76 B ≈4,000 s bez opóźnień hosta, odczytów statusu, FIFO i powtórek. Przy zerze błędów host pomija pełną mapę. Nie mierzono czasu fizycznego USB/UART.

## Porównanie generacji — 189 MHz

|Parametr|V1|V2.0|V2.0.1|V2.1|
|---|---|---|---|---|
|Sterowanie|FSM, UART tekstowy|ACK na końcu|ACK na końcu + DUT|kredyt + rozliczenie|
|PHY / sekwencer MHz|189 / 27|189 / 27|189 / 27|189 / 27|
|Siatka próbki ns|5,291, stałe nastawy|5,291|5,291|2,646|
|Siatka RC / RP przy stałym RAS low, ns|b.d.|37,037 / 37,037|37,037 / 37,037|5,291 / 5,291 w strumieniu|
|READ / WRITE bez refresh, ns¹|b.d.|592,593 / 592,593|592,593 / 592,593|365,079 / 365,079|
|Classic ms¹|b.d.|851,313444|851,340148|519,371148|
|LUT / FF|b.d.|6572 / 5173|7495 / 5375|8011 / 6555|
|BSRAM / DSP|b.d.|22 / 2,5|22 / 2,5|22 / 4,5|
|WNS setup / hold ns|b.d.|+0,859 / +0,211|+1,267 / +0,217|+0,241 / +0,199|
|Naruszenia S / H|b.d.|0 / 0|0 / 0|0 / 0|
|Max odstęp aktywacji wiersza µs¹|b.d.²|3413,333|3413,333|3413,492|
|Testy|odtworzono błędy|59 .NET, 27 przypadków|64 .NET, 37 przypadków|72 .NET, 38 + macierze|

¹ Autonomiczny Classic, czas dostępu oznacza slot danych, a nie katalogowy tRAC. Max wiersza to maksimum między zaobserwowanymi aktywacjami tego samego wiersza w RUN, w tym dostępami danych. Nie obejmuje czasu bez danych przed pierwszą i po ostatniej aktywacji. ² W [audycie V1](V1_AUDIT.md) odtworzono 26,601 ms między CAS w MATS+ 80 ns; inny punkt odniesienia, nie wstawiono zamiast maksimum RAS. b.d. = brak porównywalnego pomiaru lub raportu.

Odtwarzanie B: ustaw zmienną środowiskową BENCH na nowy identyfikator i uruchom python fpga20kprimer/sim/full.py 189. Bez tej zmiennej skrypt wykonuje autonomiczny Classic. Wersja A: commit 5816ea7, własny log. Nie porównywać czasu zajętego przez sam symulator.
