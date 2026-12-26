using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Avalonia.Platform.Storage;

namespace DramTester.App;

public sealed partial class App : Application
{
    internal static bool VerificationFailed;
    [STAThread]
    public static void Main(string[] args)
    {
        try
        {
            AppBuilder.Configure<App>().UsePlatformDetect().StartWithClassicDesktopLifetime(args);
            if (VerificationFailed) Environment.ExitCode = 1;
        }
        catch (Exception ex) when (args.Contains("--demo") && args.Contains("--verify-ui"))
        {
            File.WriteAllText(Path.Combine(AppContext.BaseDirectory, "verification-error.log"), ex.ToString());
            Environment.ExitCode = 1;
        }
    }
    public override void Initialize() => AvaloniaXamlLoader.Load(this);
    public override void OnFrameworkInitializationCompleted()
    {
        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            var args = desktop.Args ?? [];
            desktop.MainWindow = new Shell(args.Contains("--demo"), args.Contains("--demo") && args.Contains("--verify-ui"));
        }
        base.OnFrameworkInitializationCompleted();
    }
}

internal sealed record Preferences(int X, int Y, double Width, double Height, TestConfig Config, int Scenario, string? Port = null, int Tab = 6);
internal sealed partial class BenchViewModel : ObservableObject
{
    public Tester Device { get; }
    public Snapshot Status => Device.Status;
    public bool Connected => Device.Connected;
    public bool Busy { get; private set; }
    readonly SemaphoreSlim io = new(1, 1);
    [ObservableProperty] string notice = "";
    [ObservableProperty] bool warning;
    public CancellationTokenSource? Sweep { get; set; }
    public event Action? Changed;
    public BenchViewModel(bool demo, string? storageFolder) => Device = new(demo, storageFolder);
    public void Say(string msg, bool error = false) { Warning = error; Notice = msg; }
    public async Task Run(Func<Task> action, string? success = null)
    {
        await io.WaitAsync();
        Busy = true;
        try
        {
            await action();
            if (success != null) Say(success);
        }
        catch (OperationCanceledException) { Say("Anulowano."); }
        catch (Exception ex) { Say(ex.Message, true); }
        finally { Busy = false; io.Release(); Changed?.Invoke(); }
    }
    [RelayCommand]
    public async Task PollAsync()
    {
        if (!Connected || Busy || Sweep != null) return;
        await Run(Device.PollAsync);
    }
    [RelayCommand]
    public async Task StopAsync()
    {
        if (Sweep != null) { Sweep.Cancel(); return; }
        await Run(Device.StopAsync, "Zatrzymywanie po bieżącej operacji");
    }
    [RelayCommand]
    public Task PauseAsync() => Run(Status.State == DeviceState.Paused ? Device.ResumeAsync : Device.PauseAsync);
}

internal sealed partial class Shell : Window
{
    readonly BenchViewModel vm;
    Tester Device => vm.Device;
    readonly TextBlock connection = T(), firmware = T("", 12, Muted), notice = T("", 13, Amber), status = T("", 13, Muted, true, true);
    readonly ComboBox port = Pick([]), baud = Pick(["115200"]);
    readonly Button connect;
    readonly DispatcherTimer timer = new() { Interval = TimeSpan.FromMilliseconds(100) };
    readonly string settings;
    string? preferredPort;
    readonly ContentControl host = new() { HorizontalContentAlignment = H.Stretch, VerticalContentAlignment = V.Stretch };
    readonly List<Button> navigation = [];
    readonly Control[] pages;
    readonly bool verify;
    bool closing;
    int tab;
    readonly List<IDisposable> resources = [];
    readonly static JsonSerializerOptions Json = new() { WriteIndented = true };
    public Shell(bool demo, bool verify)
    {
        this.verify = verify;
        if (verify && Environment.GetCommandLineArgs().Contains("--audit-layout"))
            SystemDecorations = SystemDecorations.None;
        resources.Add(reportMap);vm = new(demo, verify ? CaptureFolder : null); DataContext = vm;
        Title = "41464 DRAM Tester v2.2.0" + (demo ? "   •   DEMO" : "");
        using (var icon = AssetLoader.Open(new Uri("avares://DramTester/Assets/DramTester.ico")))
            Icon = new WindowIcon(icon);
        Width = 1440; Height = 900; MinWidth = 720; MinHeight = 500;
        WindowStartupLocation = WindowStartupLocation.CenterScreen;
        settings = Path.Combine(HistoryStore.Home, demo ? "demo-ui.json" : "ui.json");
        connect = Btn("Połącz", () => Run(Toggle));
        connection.FontSize = 13;
        notice.TextTrimming = TextTrimming.CharacterEllipsis;
        notice.MaxWidth = 530;
        vm.PropertyChanged += (_, _) =>
        {
            notice.Text = vm.Notice; ToolTip.SetTip(notice, vm.Notice); notice.Foreground = vm.Warning ? Amber : Muted;
        };
        var nav = Line(0);
        foreach (var name in new[] { "TEST", "TIMINGI", "RETENCJA", "CHARAKTERYSTYKA", "HISTORIA", "URZĄDZENIE" })
        {
            int idx = navigation.Count;
            var b = Btn(name, () => OpenPage(idx)); b.Classes.Add("nav");
            nav.Children.Add(b); navigation.Add(b);
        }
        var assistant=Btn("ASYSTENT",()=>OpenPage(6)); assistant.Classes.Add("nav");
        navigation.Add(assistant);nav.Children.Insert(0,assistant);
        pages = [TestPage(), TimingPage(), SweepPage(true), SweepPage(false), HistoryPage(), DevicePage(), AssistantPage()];
        var menu=Col("*,136",nav,Btn("Pomoc   F1",()=>ShowHelp(tab==1?wave.Highlight??"Sygnały":DefaultHelp)));
        var surface=new Grid { Children={host,helpDock} };
        InitHelp();lessonTimer.Tick+=(_,_)=>lessonNext?.Invoke();
        var footer = Col("648,*,160", status, notice, Btn("Eksportuj wyniki ↗", () => Run(() => Export(Device.Current))));
        var frame = Row("Auto,Auto,*,Auto", Header(), menu, surface, footer);
        frame.Margin = new(16, 12); frame.MaxWidth = 1848; frame.MaxHeight = 1200;
        frame.MinWidth = 1192; frame.MinHeight = 672;
        Content = new ScrollViewer { Background = Black, HorizontalScrollBarVisibility = ScrollBarVisibility.Auto, Content = frame };
        // Give the dashboard a finite viewport, including when a small monitor needs scrolling.
        SizeChanged += (_, e) => { frame.Width = Math.Max(1192, e.NewSize.Width - 32); frame.Height = Math.Max(672, e.NewSize.Height - 24); };
        OpenPage(6); SetConfig(new TestConfig()); LoadSettings();
        port.SelectionChanged += (_, _) =>
        {
            if (port.SelectedItem is string id) preferredPort = id;
        };
        RefreshPorts();
        vm.Changed += Refresh;
        timer.Tick += (_, _) => { if(tab!=6||lessonMode==null) vm.PollCommand.Execute(null); };
        Opened += async (_, _) =>
        {
            if (demo) await vm.Run(Toggle);
            Refresh(); timer.Start();
            if (verify) await VerifyAsync();
        };
        Closing += Shutdown;
    }
    void LoadSettings()
    {
        if (verify || !File.Exists(settings)) return;
        try
        {
            var p = JsonSerializer.Deserialize<Preferences>(File.ReadAllText(settings))!;
            if (!Device.Demo) preferredPort = p.Port;
            var screen = Screens.ScreenFromPoint(new(p.X + 60, p.Y + 10));
            if (screen != null && screen.WorkingArea.Contains(new PixelPoint(p.X + 60, p.Y + 10)))
            {
                WindowStartupLocation = WindowStartupLocation.Manual; Position = new(p.X, p.Y);
                Width = Math.Min(p.Width, screen.WorkingArea.Width / screen.Scaling);
                Height = Math.Min(p.Height, screen.WorkingArea.Height / screen.Scaling);
            }
            SetConfig(p.Config); scenario.SelectedIndex = p.Scenario; OpenPage(p.Tab is >=0 and <=6?p.Tab:6);
        }
        catch (Exception e) { vm.Say("Ustawienia: " + e.Message, true); }
    }
    async void Shutdown(object? sender, WindowClosingEventArgs e)
    {
        if (closing) return;
        closing = true; e.Cancel = true; timer.Stop(); vm.Sweep?.Cancel();
        try
        {
            if (!verify)
            {
                Directory.CreateDirectory(Path.GetDirectoryName(settings)!);
                var p = new Preferences(Position.X, Position.Y, Width, Height, ReadConfig(), scenario.SelectedIndex,
                    Device.Demo ? null : preferredPort,tab);
                await File.WriteAllTextAsync(settings, JsonSerializer.Serialize(p, Json));
            }
        }
        catch (Exception ex) { System.Diagnostics.Trace.WriteLine(ex); }
        finally
        {
            try { if(assistantTask!=null)await assistantTask; await Device.DisposeAsync(); }
            finally { foreach (var d in resources) d.Dispose(); Dispatcher.UIThread.Post(Close); }
        }
    }
    void OpenPage(int index)
    {
        CloseHelp(); lessonTimer.Stop(); tab = index;
        host.Content = pages[index];
        for (int i = 0; i < navigation.Count; i++)
        {
            navigation[i].BorderBrush = i == index ? Mint : Brushes.Transparent;
            navigation[i].Foreground = i == index ? Mint : Muted;
        }
        if (index == 4 && vm.Sweep==null) Run(LoadHistory);
        Refresh();
    }
    Control Header()
    {
        var chip = new Avalonia.Controls.Shapes.Path
        {
            Data = Geometry.Parse("M5,3 H29 V31 H5 Z M0,7 H5 M0,14 H5 M0,21 H5 M0,28 H5 M29,7 H34 M29,14 H34 M29,21 H34 M29,28 H34 M9,22 H14 V12 H20 V22 H25"),
            Stroke = Mint,
            StrokeThickness = 2,
            Width = 36,
            Height = 36,
            VerticalAlignment = V.Center
        };
        var brand = Line(8, chip, T("41464", 23, Ink, true, true), T("/", 20, Muted), T("DRAM Tester", 20, Ink, true), Card(T("v2.2.0", 12, Mint, true), 4, Elevated));
        var badge = Card(T("DEMO", 13, Lilac, true), 8, Elevated); badge.IsVisible = Device.Demo;
        var reload = Btn("↻", RefreshPorts);
        reload.Classes.Add("icon"); reload.FontSize = 18;
        ToolTip.SetTip(reload, "Odśwież listę portów");
        badge.Height = 32; badge.Padding = new(8, 0); badge.VerticalAlignment = V.Center;
        return Col("Auto,*,80,Auto,104,120,112,32,104", brand, T("Tang Primer 20K", 14, Muted), Right(firmware), badge, connection, port, baud, reload, connect);
    }
    void RefreshPorts()
    {
        if (vm.Connected) return;
        try { SetPorts(Device.Demo ? ["DEMO"] : Tester.Ports(), Device.Demo ? "DEMO" : preferredPort); }
        catch (Exception e) { vm.Say(e.Message, true); }
    }
    void SetPorts(string[] available, string? preferred)
    {
        port.SelectedItem = null;
        port.ItemsSource = available;
        port.SelectedItem = available.FirstOrDefault(id => string.Equals(id, preferred, StringComparison.OrdinalIgnoreCase));
    }
    async Task Toggle()
    {
        if (vm.Connected) await Device.DisconnectAsync();
        else
        {
            if (port.SelectedItem is not string id) throw new InvalidOperationException("Wybierz port.");
            await Device.ConnectAsync(id, int.Parse((string)baud.SelectedItem!));
            if (profile.MHz != Device.MHz) SetProfile(TimingProfile.Create(profile.Speed, Device.MHz));
            UpdateExplanation();preview?.Invoke();
        }
    }
    void Run(Func<Task> f, string? message = null) => _ = vm.Run(f, message);
    void Refresh()
    {
        var s = vm.Status;
        bool on = vm.Connected;
        connect.Content = on ? "Rozłącz" : "Połącz";
        port.IsHitTestVisible = baud.IsHitTestVisible = port.Focusable = baud.Focusable = !on;
        connect.IsEnabled = vm.Sweep == null;
        connection.Text = on ? "●  Połączono" : "○  Rozłączono"; connection.Foreground = on ? Mint : Muted;
        firmware.Text = on ? "FW " + Device.Firmware : "";
        status.Text = on ? $"PLL {(s.Pll ? "LOCK" : "   —")}  {Device.MHz:g} MHz   •   DUT ster. {(s.Power ? " ON" : "OFF")}   •   {Device.Config.Timing.Speed,3} ns   •   DTP {(Device.Streaming?"1.2":"1.1")}   •   CRC {Device.CrcErrors}" : "OFFLINE   •   Brak danych urządzenia";
        foreach (var sweep in sweeps)
        {
            sweep.start.IsEnabled = on && !s.Active && vm.Sweep == null;
            sweep.stop.IsEnabled = vm.Sweep != null;
            sweep.form.IsEnabled = vm.Sweep == null;
        }
        pages[5].IsEnabled=pages[1].IsEnabled=vm.Sweep==null;
        UpdateAssistant();
        UpdateTest(s);
        UpdateDevice();RefreshMonitor(s);UpdateUnits();
    }
    async Task<string?> PathFor(string stem, string extension)
    {
        var f = await StorageProvider.SaveFilePickerAsync(new()
        {
            Title = "Zapisz wyniki",
            SuggestedFileName = stem + "." + extension,
            DefaultExtension = extension,
            FileTypeChoices = [new(extension.ToUpperInvariant()) { Patterns = ["*." + extension] }]
        });
        return f?.TryGetLocalPath();
    }
    async Task Export(Session s, string ext = "json")
    {
        if (s.Result.RunId == 0) throw new InvalidOperationException("Brak wyników do eksportu.");
        if (await PathFor("41464-" + s.Result.RunId, ext) is string p)
        { await HistoryStore.ExportAsync(p, s); vm.Say("Zapisano " + p); }
    }
}
