# Pomoc kontekstowa

Najedź na pole, ustaw fokus i naciśnij **F1** albo kliknij podkreśloną nazwę w TIMINGACH. ESC zamyka panel. Z przycisku Pomoc wybierz Podręcznik; wyszukuj np. „wiersz”, „szybkość”, „refresh”, „walking”. Powiązane tematy i przejścia do kart nie uruchamiają testów.

[Tematy offline](../application/src/Core/HelpService.cs) są wspólne dla podpowiedzi, panelu i indeksu. [Kontekst](../application/src/App/ContextHelp.cs) rozpoznaje też rodzica pola edycyjnego. Część przycisków korzysta z tematu całego widoku. W tabeli wskaż parametr, aby zobaczyć wymiar na [diagramie](../application/src/App/TimingPage.cs). Kliknięcie obszaru wymiarowego działa w drugą stronę. Przeciąganie pozostaje edycją. Wybierz właściwy cykl: np. tWP w WRITE, Sample w READ. W REFRESH nie ma CAS ani próbki.

Miętowa linia = plan, zielony pas = przewidywanie, niebieski wymiar = ograniczenie, pomarańczowy = wymiar planu, fiolet = pozycja Sample. Analizator pokazuje osobny ślad DQ, nie analogowy przebieg. Dane MONITOR i TRACE odnoszą się do ostatniego testu, nie niezastosowanej edycji.

**Jak działa DRAM?** to lokalna lekcja z adresem przykładowym 41B7. Zmieniaj READ/WRITE/REFRESH, zatrzymaj odtwarzanie lub przechodź krokami. Ten sam numer taktu oznacza równoczesne zdarzenia. Czas slajdu nie jest skalą czasu PHY. [Kod lekcji](../application/src/App/Education.cs).

Źródła: [timingi i katalogi producentów](DRAM_TIMINGS.md), [sekwencje](TEST_ALGORITHMS.md), [retencja](RETENTION.md), [architektura](V2_1_ARCHITECTURE.md), [DTP](../protocol/DTP_SPEC.md). Dodatkowo [TI TMS4464-12, MOS Memory Data Book 1989, s. 119 PDF](https://ftpmirror.your.org/pub/misc/bitsavers/components/ti/_dataBooks/1989_TI_MOS_Memory_Data_Book.pdf#page=119): 120/60 ns, cykl ≥220 ns, refresh do 4 ms. Nie uogólniaj parametrów na każdy układ 64K×4.
