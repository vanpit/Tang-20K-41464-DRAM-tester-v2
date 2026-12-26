# Warstwa sterująca .NET 10

## Klient 2.2.0, firmware bez zmian

[Plan](../application/src/Core/DiagnosticProcedure.cs) tworzy pojedyncze TestConfig z TimingProfile i waliduje je przez Payload. [Runner](../application/src/Core/DiagnosticRunner.cs) korzysta z istniejącego Tester i kontroli sesji. Token anulowania jest sprawdzany również między VALIDATE i START. Serię blokuje wspólny stan z przemiataniem. UI otrzymuje podsumowanie ostatnich etapów, a nie współdzieloną mutowalną listę. Limit czasu jest realizowany przez PC, nie watchdog FPGA.

Bez migracji istniejących wierszy: dodatkowe tabele reports (nagłówek, mapa OR, trafienia i ustalenia) i report_parts (kolejne porcje obserwacji w transakcji z nagłówkiem). Identyfikator serii GUID; obserwacja ma numer sesji SQLite oraz odrębny Run ID. Brak zapisanego końca oznacza ostatni niepełny zapis. Podczas awarii łączności etap bez sesji końcowej może mieć SessionId 0. Niepełna mapa nie potwierdza braku błędów. Nagłe zabicie procesu może pozostawić nowsze pojedyncze sesje poza ostatnim zapisem serii. Nie ma automatycznego wznowienia.

Eksport [raportu](../application/src/Core/DiagnosticReportExporter.cs) nie wymaga sieci. [Reguły](DIAGNOSTIC_RULES.md) nie korzystają z numeru scenariusza DEMO. Nowy scenariusz 17 zwraca przy wczesnym odczycie szachownicy poprzednie słowo. Szybkość animacji i próg modelu nie są pomiarami.

## Podstawy DTP

Kod [Core](../application/src/Core) nie odwołuje się do Avalonia. UI korzysta z klasy `Tester`, która serializuje operacje, pamięta Run ID, pobiera wyniki i zapisuje sesje. W normalnej pracy aktualizację inicjuje zegar UI, bez kolejki nieograniczonej liczby wywołań. Odłączenie nie wysyła STOP. Niezależnie od trybu rozpoczynaj pracę od sprawdzenia, czy wybrano właściwy egzemplarz. DTP nie identyfikuje programatora JTAG.

## Budowanie, profile, testowanie

Polecenia z katalogu głównego, przy .NET 10 i Pythonie 3:

```powershell
python application/generate.py
dotnet run --file application/profiles.cs -- profiles 189
dotnet test application/tests/Tests.csproj -c Release
```

Pierwsze dwa polecenia służą regeneracji plików po zmianie [komend](../protocol/commands.json) lub [modelu timingów](../application/src/Core/TimingProfile.cs). Nie są konieczne do zwykłego uruchomienia. Zestaw użyty do weryfikacji: SDK 10.0.404, System.IO.Ports 10.0.0, Microsoft.Data.Sqlite 10.0.16, xUnit 2.9.3. Brak fizycznej transmisji w testach.

## DTP i dane

- [Dtp.cs](../application/src/Core/Dtp.cs): kodek, parser strumienia, klient i interfejs transportu. Parametry i układ bajtów w [specyfikacji](../protocol/DTP_SPEC.md); konwersje domenowe w [Payload.cs](../application/src/Core/Payload.cs). Port szeregowy otwierany tylko na wyraźne polecenie po podaniu nazwy. 115200, 8N1, bez handshake. Tryb DEMO zawsze tworzy wewnętrzny kanał zamiast SerialPort.
- Żądania mają maksymalnie trzy próby po 800 ms z tym samym sequence ID. Klient dopasowuje typ, polecenie i numer odpowiedzi. Pakiety EVENT trafiają do oddzielnego zdarzenia; **źródłem stanu dla UI jest odpytywanie**, nie niezawodność zdarzeń. Obce i opóźnione odpowiedzi nie kończą bieżącego żądania. Timeout usuwa niedokończoną ramkę; po przekroczeniu rozmiaru parser czeka na separator. Powtórzenie START jest deduplikowane w obrębie pamiętanego ID urządzenia; nie należy zakładać trwałej deduplikacji po resecie. Utrata odpowiedzi na zmianę stanu może wymagać ponownego odczytania statusu.
- HELLO identyfikuje DTP1 i częstotliwość dla przeliczeń. Przy nowym połączeniu sprzętowym klient odczytuje także możliwości, konfigurację, harmonogram i status. Dołączenie do aktywnego RUN nie uruchamia kolejnego testu. Czas sesji przy dołączeniu jest czasem obserwacji, a nie odtworzonym czasem sprzed połączenia. Run ID ma znaczenie w ramach uruchomienia FPGA, nie jest trwałym identyfikatorem kości. Po resecie lub podmianie urządzenia na tym samym porcie należy ponownie sprawdzić metadane. Numer sesji SQLite jest niezależny.
- Zatwierdzanie przed testem: kopia konfiguracji → walidacja hosta → SET_CONFIG → SET_TIMINGS → VALIDATE_CONFIG → START_TEST. Konfiguracja uruchomionego testu jest stała. Te polecenia nie są pojedynczą transakcją łącza: po utracie komunikacji podczas ustawiania należy odczytać bieżące wartości i ponowić pełną konfigurację, zanim użyje się autonomicznego START.
- Bieżące statystyki, szczegóły i mapa są pobierane osobnymi żądaniami, więc ich chwilowe wartości nie muszą dotyczyć tego samego taktu. Po zakończeniu pobierane są GET_RESULTS, DQ i, jeśli wystąpił błąd, do 32 rekordów, ostatni rekord oraz cała mapa (512 × 64 B). To zajmuje kilka sekund przy 115200; nie wymaga zasilania DUT. Na końcu klient ponownie sprawdza Run ID. Brak wpisu błędu nie oznacza poprawnego odczytu. W trakcie rzeczywistych prób nie malujemy pełnej mapy na zielono na podstawie samego braku błędów; pokrycie częściowe rekonstruuje się z obu liczników i planu, oddzielając zapis, porównanie i pełny zestaw. Po zakończeniu pobierane są również dane [monitora i śladu DTP 1.2](../protocol/DTP_SPEC.md). Wcześniejsze powtórzenie błędu wymaga co najmniej dwóch obserwacji, nie maski OR.
- `Complete` mówi o ukończeniu punktu pomiarowego; odrębne `Dropped` mówi o brakach szczegółów. Wartość Hits jest dolnym ograniczeniem liczby obserwacji, w DEMO nasycanym przy 255. Nie przeliczaj na jej podstawie globalnego wyniku.
- QUICK = checkerboard; CLASSIC_V1 = XOR i MATS+; STANDARD dodaje March C−; EXTENDED = warianty 1–14, BURN_IN dodatkowo powtarza je do STOP. LEGACY_STRESS oznacza **pracę poza normalnym wymaganiem refresh**. Zadany algorytm, wersje natywne i zakres jednej kolumny mogą działać bez PC. Niestandardowa lista i prostokąt są na sprzęcie realizowane jako seria osobnych Run ID według algorytmu i kolumny. Po każdej części zapisywana jest sesja; wynik końcowy agreguje błędy, ale rozłączenie przerywa koordynację następnych części. Samodzielny START nie obsłuży takiego planu. W DEMO można przejść taką listę w jednej symulacji.
- Ręczny tryb POWER wymaga READY przed READ/WRITE, ma 10 s ochrony i nie jest pomiarem napięcia. LED i trigger są konfigurowane komendami DTP, nie bezpośrednio przez GPIO. Brak API programowania FPGA.

## DEMO i eksperymenty

[DemoLink.cs](../application/src/Core/DemoLink.cs) dekoduje te same ramki, a [Simulation.cs](../application/src/Core/Simulation.cs) wykonuje operacje na tablicy 65536 słów, zgodnie z kolejnością elementów March. Wiersz retencji jest zapisywany i odczytywany osobno. Czas przerwy jest argumentem modelu uszkodzeń, nie rzeczywistym oczekiwaniem. Zegar animacji DEMO nie jest pomiarem szybkości RTL. Symulator przechodzi partiami przy odczycie stanu, z uwzględnieniem czasu zegara monotonicznego. Dla UI udostępnia też rozszerzone dane poza UART: pełną mapę weryfikacji, liczbę trafień, fazę, postęp i rekordy, aby nie przenosić ich tysiącami ramek na sekundę. Osobny test bez tego skrótu przesyła wszystkie bloki drogą DTP.

Scenariusze obejmują zdrową kość, adres 41B7h (obcięty do zakresu), DQ2 stuck-at-0, wiersz 61h, kolumnę 92h, błędy sporadyczne, alias A8, syntetyczny próg czasowy, słabą retencję, liczne błędy, utratę połączenia, wadliwy CRC, przepełnienie FIFO, utratę LOCK, stałe F/0 oraz dane resztkowe. Wybrany błąd może nie ujawnić się przy danym wzorcu lub zakresie. Losowania korzystają z Seed; czas wystąpienia w UI może się różnić. Test demo nie dowodzi własności elektrycznych ani zachowania fizycznego portu.

[Sweeps.cs](../application/src/Core/Sweeps.cs) obsługuje serie liniowe i logarytmiczne w obie strony, dwie osie oraz ponowienie najniższej zaakceptowanej wartości X dla każdego Y. Maksymalnie 1024 punkty z mapami na serię przed ponowieniami. Każdy punkt na urządzeniu to osobna próba sprzętowa. Niezadane zbocza końcowe mogą być odsuwane, by nie odciąć próbki. Próby naruszające minimalne odstępy są oznaczone jako INVALID, a nie jako niepowodzenie pamięci. Osie oznaczają wartości efektywne; żądanie, delta, takty, faza w TIMINGS, powtórzenie i recheck są zachowane. Dostępne też takty i półtakty (DDR, Sample 1D). Wyniki mieszane oznaczają MARGINAL; nieważny plan to INVALID. Granica nie jest certyfikacją. Przy wyborze „Zbyt wolna pamięć” w DEMO warto przemiatać Sample 100–215 ns. Przy „Słabej retencji” użyj 1–128 ms, mnożnik 2.

## Historia

[HistoryStore.cs](../application/src/Core/HistoryStore.cs) przechowuje metadane indeksu i skompresowaną Brotli migawkę JSON w dwóch bazach w `%LOCALAPPDATA%\41464 DRAM Tester v2`: `demo.db` i `measurements.db`. Próba zapisu wyniku w niewłaściwej bazie kończy się błędem. W eksporcie JSON tablice bajtowe są kodowane Base64; indeks mapy to 256 × wiersz + kolumna. CSV sesji składa się z tabeli podsumowania, tabeli niezerowych masek i szczegółów; CSV serii z pojedynczej tabeli. Separator to średnik, liczby używają kropki, kodowanie UTF-8. Wersja JSON zachowuje szerszy zestaw danych niż CSV.
