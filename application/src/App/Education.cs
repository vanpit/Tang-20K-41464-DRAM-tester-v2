namespace DramTester.App;

internal sealed partial class Shell
{
    readonly DispatcherTimer lessonTimer = new() { Interval = TimeSpan.FromSeconds(2) };
    Action? lessonNext;
    int lessonIndex;
    ComboBox? lessonMode;
    void Education()
    {
        if (vm.Sweep != null || vm.Status.Active || vm.Status.Power) { vm.Say("Poczekaj na zakończenie procedury.", true); return; }
        OpenPage(6);
        var mode = lessonMode = Pick(["READ • odczyt", "WRITE • zapis", "REFRESH • odnowienie"]);
        var diagram = new Waveform { Profile = profile with { Values = new(profile.Values) }, IsHitTestVisible = false };
        var matrix = new DramMatrix { Height = 184 };
        var heading = T("", 18, Mint, true); var caption = Note("", Ink); var signals = T("", 14, Amber, true, true);
        var data = Note(""); var prev = Btn("Poprzedni krok", () => { }); var next = Btn("Następny krok", () => { });
        var s = diagram.Profile.Schedule(); int r = s[6], c = r + s[1], col = r + s[0], ch = r + s[3], rh = r + s[4];
        double sample = r + s[2] + s[7] * .5;
        (double Tick, string Text)[][] steps = [
            [(0,"Adres wiersza 41 trafia na wspólne linie A0–A7."),(r,"RAS↓ zatrzaskuje adres wiersza."),
             (r,"Otwarcie wiersza uruchamia odczyt i odtworzenie ładunku."),(col,"Na tych samych liniach pojawia się kolumna B7."),
             (c,"CAS↓ wybiera kolumnę B7."),(c,"Równocześnie OE↓ włącza wyjścia DRAM."),
             (c+1,"Czekamy na ustalenie DQ. Nie znamy analogowej chwili pojawienia się danych."),
             (sample,"FPGA pobiera cztery bity. A to przykład, nie zarejestrowana próbka."),
             (ch,"CAS↑ i OE↑ rozpoczynają zwalnianie DQ. Uwzględnij tOFF."),(rh,"RAS↑ zamyka wiersz. Precharge przygotowuje następny cykl.")],
            [(0,"Przygotuj przykładowe dane A = 1010."),(0,"Jednocześnie ustaw DIR na zapis przy odizolowanym U3 i podaj adres wiersza."),
             (r-3,"Włącz U3 i WE↓ trzy takty przed RAS↓."),(r,"RAS↓ otwiera wiersz 41."),(col,"Przełącz adres na kolumnę B7."),
             (c,"CAS↓ przy aktywnym WE zapisuje dane. OE pozostaje wysokie."),(ch,"CAS↑ kończy impuls kolumny. Zachowaj czas recovery."),
             (rh,"RAS↑ zamyka wiersz, U3 izoluje dane. WE i DIN zostaną zwolnione przed następnym cyklem.")],
            [(0,"Wybierz wiersz 41, bez kolumny."),(r,"RAS↓ otwiera wiersz, CAS pozostaje wysokie."),
             (r+1,"Wzmacniacze odtwarzają wartości w całym wierszu. Nie porównujemy DQ."),
             (rh,"RAS↑ rozpoczyna precharge."),(s[5],"Następny w kolejce jest wiersz 42. Odstęp zależy od planisty refresh.")]];
        void Move(int delta)
        {
            int m = mode.SelectedIndex;
            var seq = steps[m]; lessonIndex = Math.Clamp(lessonIndex + delta, 0, seq.Length - 1);
            var (t, text) = seq[lessonIndex]; bool open = t >= r && t < rh, cas = m != 2 && t >= c && t < ch;
            heading.Text = $"Krok {lessonIndex + 1} z {seq.Length}   /   {t:g} T"; caption.Text = text;
            signals.Text = $"RAS {(open ? 0 : 1)}   CAS {(cas ? 0 : 1)}   WE {(m == 1 && t >= r - 3 ? 0 : 1)}   OE {(m == 0 && cas ? 0 : 1)}";
            data.Text = $"Adres: {(m == 2 ? "wiersz " + (lessonIndex == 4 ? "42" : "41") : "0x41B7")}   •   DQ: {(m == 1 ? "A / FPGA" : m == 0 && t == sample ? "A / przykład" : m == 0 && t >= c && t < rh ? "nieustalone" : "Hi-Z / plan")}";
            diagram.Mode = m; diagram.CursorTick = t; diagram.InvalidateVisual();
            matrix.Open = open; matrix.Selected = cas; matrix.InvalidateVisual();
            prev.IsEnabled = lessonIndex > 0; next.IsEnabled = lessonIndex < seq.Length - 1;
            if (!next.IsEnabled) lessonTimer.Stop();
        }
        prev.Click += (_, _) => Move(-1); next.Click += (_, _) => Move(1); lessonNext = () => Move(1);
        mode.SelectionChanged += (_, _) => { lessonTimer.Stop(); Move(-100); }; Move(0);
        assistantBody.Child = Row("Auto,*,Auto", Col("*,232,156", T("Jak działa pamięć DRAM?", 24, Ink, true), mode, Btn("Wróć do wyboru", () => { lessonTimer.Stop(); lessonMode = null; Home(); })),
            Col("376,*", Card(Scroll(Stack(12, heading, matrix, signals, data, caption, Note("Uproszczony fragment matrycy. Wizualizacja zasady działania • bez poleceń DTP.", Amber)))),
                Card(diagram)), Peers(prev, next, Btn("Odtwórz", () => { if (!next.IsEnabled) Move(-100); lessonTimer.Start(); }, Mint), Btn("Pauza", lessonTimer.Stop), Btn("Od początku", () => { lessonTimer.Stop(); Move(-100); })));
    }
}

internal sealed class DramMatrix : Control
{
    public bool Open, Selected;
    public override void Render(DrawingContext dc)
    {
        for (int i = 0; i < 8; i++)
        {
            DrawText(dc, $"{0xB4 + i:X2}", 50 + i * 36, 0);
            DrawText(dc, $"{0x3f + i:X2}", 6, 22 + i * 20);
            for (int j = 0; j < 8; j++)
                dc.FillRectangle(Open && i == 2 ? (Selected && j == 3 ? Amber : Mint) : Selected && j == 3 ? Lilac : Rule, new Rect(40 + j * 36, 22 + i * 20, 32, 16));
        }
    }
}
