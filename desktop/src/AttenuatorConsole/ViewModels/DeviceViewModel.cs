using System.Collections.ObjectModel;
using System.Globalization;
using System.IO;
using System.Text;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using AttenuatorConsole.Controls;
using AttenuatorConsole.Core.Config;
using AttenuatorConsole.Core.Device;
using AttenuatorConsole.Core.Transport;
using AttenuatorConsole.Services;

namespace AttenuatorConsole.ViewModels;

public sealed class LogLine(string time, LogKind kind, LogEvent evt) : ObservableObject
{
    public string Time { get; } = time;
    public LogKind Kind { get; } = kind;
    public LogEvent Event { get; } = evt;
    public string Tag => Kind switch { LogKind.Tx => "TX", LogKind.Rx => "RX", LogKind.Err => "!!", LogKind.Ok => "✔", _ => "••" };
    public string Text => Event.Format(Loc.Instance.Lang);
    public void Relocalize() => Raise(nameof(Text));
}

public sealed class PresetViewModel(DeviceViewModel owner, PresetConfig cfg, string labelKey, string brushKey, bool blinks) : ObservableObject
{
    public PresetConfig Config { get; } = cfg;
    public string Key => Config.Key;
    public string Label => Loc.T(labelKey);
    public Brush Brush => (Brush)Application.Current.FindResource(brushKey);
    public bool Blinks { get; } = blinks;

    public string StepsText
    {
        get => Config.Steps.ToString(CultureInfo.InvariantCulture);
        set
        {
            if (int.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out var v))
            {
                Config.Steps = owner.Controller.Clamp(v);
                owner.ConfigChanged();
            }
            Raise();
        }
    }

    /// <summary>The attenuator is at this preset.</summary>
    public bool IsAt => owner.Controller.Position == Config.Steps && owner.Controller.IsConnected;
    /// <summary>Lamp state: blinking presets toggle with the global blink phase, Alignment is solid.</summary>
    public bool Lit => IsAt && (!Blinks || owner.Main.BlinkPhase);

    public void Refresh() { Raise(nameof(IsAt)); Raise(nameof(Lit)); }
    public void Relocalize() => Raise(nameof(Label));
    public void RefreshSteps() => Raise(nameof(StepsText));
}

public sealed class DeviceViewModel : ObservableObject, IDisposable
{
    private const int MaxLogLines = 1000;
    private readonly DispatcherTimer _toastTimer = new() { Interval = TimeSpan.FromSeconds(4) };
    private int _index;
    private bool _isMaximized;
    private string? _toast;
    private bool _toastIsError;
    private double _dragValue = double.NaN;
    private string _setValue = "";
    private string _command = "";
    private PortItem? _port;

    public DeviceViewModel(MainViewModel main, DeviceConfig cfg)
    {
        Main = main;
        Config = cfg;
        Controller = new AttenuatorController(() => main.Protocol, a => Application.Current.Dispatcher.BeginInvoke(a))
        {
            MinPos = cfg.MinPos,
            MaxPos = cfg.MaxPos,
        };
        Controller.Changed += OnControllerChanged;
        Controller.Logged += AddLog;

        Presets =
        [
            new PresetViewModel(this, Preset("max"), "p_max", "Red", blinks: true),
            new PresetViewModel(this, Preset("prod"), "p_prod", "Green", blinks: true),
            new PresetViewModel(this, Preset("align"), "p_align", "Blue", blinks: false),
        ];
        _toastTimer.Tick += (_, _) => { _toastTimer.Stop(); Toast = null; };

        ConnectCommand = new RelayCommand(ToggleConnect);
        SettingsCommand = new RelayCommand(() => Main.OpenSettings(this));
        MaximizeCommand = new RelayCommand(() => Main.ToggleMaximize(this));
        DeleteCommand = new RelayCommand(() => Main.RemoveDevice(this));
        PresetCommand = new RelayCommand(p => { if (p is PresetViewModel pv) Move(pv.Config.Steps); });
        JogCommand = new RelayCommand(p => Jog(Convert.ToInt32(p, CultureInfo.InvariantCulture)));
        GoCommand = new RelayCommand(Go);
        CommitCommand = new RelayCommand(p => { if (p is int v) Move(v); });
        SendCommand = new RelayCommand(SendFree);
        ClearLogCommand = new RelayCommand(() => Log.Clear());
        ExportLogCommand = new RelayCommand(ExportLog);
        ToggleLogCommand = new RelayCommand(() => LogOpen = !LogOpen);
        AutoCommand = new RelayCommand(() => ShowToast(Loc.T("autoToast"), false));
        ReadInfoCommand = new RelayCommand(() => Controller.ReadInfo(), () => Controller.IsConnected);
        RefreshPortsCommand = new RelayCommand(() => Main.RefreshPorts());
        SyncPortFromConfig();
    }

    private PresetConfig Preset(string key) => Config.Presets.First(p => p.Key == key);

    public MainViewModel Main { get; }
    public DeviceConfig Config { get; }
    public AttenuatorController Controller { get; }
    public IReadOnlyList<PresetViewModel> Presets { get; }
    public ObservableCollection<LogLine> Log { get; } = [];

    public ICommand ConnectCommand { get; }
    public ICommand SettingsCommand { get; }
    public ICommand MaximizeCommand { get; }
    public ICommand DeleteCommand { get; }
    public ICommand PresetCommand { get; }
    public ICommand JogCommand { get; }
    public ICommand GoCommand { get; }
    public ICommand CommitCommand { get; }
    public ICommand SendCommand { get; }
    public ICommand ClearLogCommand { get; }
    public ICommand ExportLogCommand { get; }
    public ICommand ToggleLogCommand { get; }
    public ICommand AutoCommand { get; }
    public ICommand ReadInfoCommand { get; }
    public ICommand RefreshPortsCommand { get; }

    // ------------------------------------------------------------------ header / connection

    public int Index { get => _index; set { if (Set(ref _index, value)) Raise(nameof(Number)); } }
    public string Number => (Index + 1).ToString("00", CultureInfo.InvariantCulture);

    public string Name
    {
        get => Config.Name;
        set { if (Config.Name == value) return; Config.Name = value; Raise(); ConfigChanged(); }
    }

    public IReadOnlyList<int> BaudRates { get; } = [1200, 2400, 4800, 9600, 19200, 38400, 57600, 115200];

    public int Baud
    {
        get => Config.Baud;
        set { if (Config.Baud == value) return; Config.Baud = value; Raise(); ConfigChanged(); }
    }

    public ObservableCollection<PortItem> Ports => Main.Ports;

    public PortItem? Port
    {
        get => _port;
        set
        {
            // the ComboBox pushes null while the port list is being rebuilt: keep the configured port
            if (value == null && Main.RefreshingPorts) return;
            if (!Set(ref _port, value)) return;
            var name = value?.Name ?? "";
            if (Config.Port != name) { Config.Port = name; ConfigChanged(); }
        }
    }

    /// <summary>Re-select the configured port after the port list was refreshed.</summary>
    public void SyncPortFromConfig()
    {
        _port = Main.Ports.FirstOrDefault(p => p.Name.Equals(Config.Port, StringComparison.OrdinalIgnoreCase))
                ?? Main.Ports.FirstOrDefault(p => p.Name == "");
        Raise(nameof(Port));
    }

    public bool IsConnected => Controller.IsConnected;
    public bool CanEditLink => !IsConnected && !Main.Demo;
    public string ConnectText => Loc.T(IsConnected ? "disconnect" : "connect");

    public void ToggleConnect()
    {
        if (IsConnected) { Controller.Disconnect(); return; }
        Connect();
    }

    public void Connect()
    {
        if (IsConnected) return;
        if (Main.Demo)
        {
            Controller.Connect(new DemoTransport(() => Main.Protocol, () => (Config.MinPos, Config.MaxPos), startPos: Main.NextDemoStart()));
            return;
        }
        if (string.IsNullOrEmpty(Config.Port)) { ShowToast(Loc.T("t_noPort"), true); return; }
        var other = Main.Devices.FirstOrDefault(d => d != this && d.IsConnected && !d.Controller.IsDemo
                                                     && d.Config.Port.Equals(Config.Port, StringComparison.OrdinalIgnoreCase));
        if (other != null) { ShowToast(Loc.T("portInUse", Config.Port, other.Name), true); return; }

        SerialTransport? t = null;
        try
        {
            t = new SerialTransport(Config.Port, Config.Baud, Config.DataBits, SerialTransport.ParseParity(Config.Parity),
                SerialTransport.ParseStopBits(Config.StopBits), SerialTransport.ParseFlow(Config.FlowControl));
            t.Open();
            Controller.Connect(t);
        }
        catch (Exception ex)
        {
            t?.Dispose();
            var msg = Loc.T("t_openFail", Config.Port, ex is UnauthorizedAccessException ? "Access denied / port in use" : ex.Message);
            AddLog(LogEvent.Text(LogKind.Err, msg));
            ShowToast(msg, true);
        }
    }

    // ------------------------------------------------------------------ status display

    public DeviceStatus Status => Controller.Status;
    public string StatusKey => Status switch
    {
        DeviceStatus.Sync => "sync", DeviceStatus.Ready => "ready", DeviceStatus.Busy => "busy",
        DeviceStatus.NoResponse => "noresp", _ => "off",
    };
    public string BannerText => Loc.T("b_" + StatusKey);
    public string BannerSub => Status == DeviceStatus.Off || Controller.LinkDescription == null
        ? Loc.T("bs_" + StatusKey)
        : Loc.T("bs_" + StatusKey) + " · " + (Controller.IsDemo ? "DEMO" : Controller.LinkDescription);

    public string PositionText => Controller.Position?.ToString(CultureInfo.InvariantCulture) ?? "—";
    public string LimitText => Loc.T("limitLbl", Config.MinPos, Config.MaxPos);
    public string TraText => Controller.Transmission?.ToString("0.0", CultureInfo.InvariantCulture) ?? "—";
    public string EgyText => Controller.Energy ?? "—";
    public string RefText => Controller.Reference ?? "—";
    public string DevInfo => $"AVE {Controller.AverageCount ?? "—"} · CYC {Controller.CycleTime ?? "—"} · Loop {(Controller.LoopActive is bool b ? (b ? "ON" : "OFF") : "—")}";

    /// <summary>"Selected / Moving to / Position reached" line under the big number.</summary>
    public string ArriveText =>
        !double.IsNaN(DragValue) ? Loc.T("dragSel", (int)Controller.Clamp((int)DragValue)) :
        Controller.Target is int t ? Loc.T("moving", t) :
        Controller.Arrived && Controller.IsConnected ? Loc.T("arrived", Controller.Position) : "";
    /// <summary>drag | moving | arrived | none (for colouring).</summary>
    public string ArriveKind =>
        !double.IsNaN(DragValue) ? "drag" : Controller.Target != null ? "moving" :
        Controller.Arrived && Controller.IsConnected ? "arrived" : "none";

    public bool CanControl => Controller.CanControl;
    public bool SliderLocked => !Controller.CanControl;
    public double SliderPosition => Controller.Position ?? double.NaN;
    public double SliderTarget => Controller.Target ?? double.NaN;
    public IReadOnlyList<SliderMarker> Markers => Presets.Select(p => new SliderMarker(p.Config.Steps, p.Brush)).ToList();

    public double DragValue
    {
        get => _dragValue;
        set
        {
            if (_dragValue.Equals(value)) return;
            _dragValue = value;
            Raise(); Raise(nameof(ArriveText)); Raise(nameof(ArriveKind));
        }
    }

    // ------------------------------------------------------------------ controls

    public string StepWidthText
    {
        get => Config.StepWidth.ToString(CultureInfo.InvariantCulture);
        set
        {
            if (int.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out var v) && v > 0)
            { Config.StepWidth = v; ConfigChanged(); }
            Raise();
        }
    }

    public string SetValue { get => _setValue; set => Set(ref _setValue, value); }
    public string Command { get => _command; set => Set(ref _command, value); }

    public bool ShowPolling
    {
        get => Controller.ShowPolling;
        set { Controller.ShowPolling = value; Raise(); }
    }

    public bool LogOpen
    {
        get => Config.LogOpen;
        set { if (Config.LogOpen == value) return; Config.LogOpen = value; Raise(); ConfigChanged(); }
    }

    public bool IsMaximized { get => _isMaximized; set => Set(ref _isMaximized, value); }

    public string? Toast { get => _toast; private set { Set(ref _toast, value); Raise(nameof(HasToast)); } }
    public bool HasToast => _toast != null;
    public bool ToastIsError { get => _toastIsError; private set => Set(ref _toastIsError, value); }

    public void ShowToast(string text, bool error)
    {
        ToastIsError = error;
        Toast = text;
        _toastTimer.Stop();
        _toastTimer.Start();
    }

    private void Move(int value)
    {
        var r = Controller.MoveTo(value);
        if (r != ControlResult.Ok) Warn(r);
    }

    private void Jog(int direction)
    {
        var r = Controller.Jog(direction * Math.Max(1, Config.StepWidth));
        if (r != ControlResult.Ok) Warn(r);
    }

    private void Go()
    {
        if (!int.TryParse(SetValue.Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out var v))
        {
            ShowToast(Loc.T("invalidValue", SetValue), true);
            return;
        }
        var clamped = Controller.Clamp(v);
        if (clamped != v) SetValue = clamped.ToString(CultureInfo.InvariantCulture);
        Move(clamped);
    }

    public void Home()
    {
        var r = Controller.Home();
        if (r != ControlResult.Ok) Warn(r);
    }

    private void Warn(ControlResult r) => ShowToast(Loc.T(r switch
    {
        ControlResult.NotConnected => "w_noconn",
        ControlResult.Busy => "w_busy",
        _ => "w_notready",
    }), true);

    private void SendFree()
    {
        if (!Controller.IsConnected) { Warn(ControlResult.NotConnected); return; }
        if (string.IsNullOrWhiteSpace(Command)) return;
        Controller.SendRaw(Command);
        Command = "";
    }

    // ------------------------------------------------------------------ log

    private void AddLog(LogEvent e)
    {
        Log.Add(new LogLine(DateTime.Now.ToString("HH:mm:ss.fff", CultureInfo.InvariantCulture), e.Kind, e));
        while (Log.Count > MaxLogLines) Log.RemoveAt(0);
    }

    private void ExportLog()
    {
        var dlg = new Microsoft.Win32.SaveFileDialog
        {
            Filter = Loc.T("logFilter"),
            FileName = $"{MakeSafe(Name)}_{DateTime.Now:yyyyMMdd_HHmmss}.txt",
        };
        if (dlg.ShowDialog() != true) return;
        var sb = new StringBuilder();
        foreach (var l in Log) sb.Append(l.Time).Append("  ").Append(l.Tag.PadRight(3)).Append("  ").AppendLine(l.Text);
        File.WriteAllText(dlg.FileName, sb.ToString(), new UTF8Encoding(true));
    }

    private static string MakeSafe(string s) => string.Concat(s.Select(c => Path.GetInvalidFileNameChars().Contains(c) ? '_' : c));

    // ------------------------------------------------------------------ refresh

    public void ConfigChanged() => Main.ScheduleAutosave();

    /// <summary>Settings dialog changed limits or presets.</summary>
    public void ApplyLimits()
    {
        Controller.MinPos = Config.MinPos;
        Controller.MaxPos = Config.MaxPos;
        foreach (var p in Presets) { p.Config.Steps = Controller.Clamp(p.Config.Steps); p.RefreshSteps(); }
        Raise(nameof(LimitText)); Raise(nameof(Markers));
        Raise(nameof(SliderMin)); Raise(nameof(SliderMax));
        OnControllerChanged();
        ConfigChanged();
    }

    public double SliderMin => Config.MinPos;
    public double SliderMax => Config.MaxPos;

    private void OnControllerChanged()
    {
        foreach (var n in new[] { nameof(IsConnected), nameof(CanEditLink), nameof(ConnectText), nameof(Status), nameof(StatusKey),
                     nameof(BannerText), nameof(BannerSub), nameof(PositionText), nameof(TraText), nameof(EgyText), nameof(RefText),
                     nameof(DevInfo), nameof(ArriveText), nameof(ArriveKind), nameof(CanControl), nameof(SliderLocked),
                     nameof(SliderPosition), nameof(SliderTarget) })
            Raise(n);
        foreach (var p in Presets) p.Refresh();
    }

    public void OnBlink() { foreach (var p in Presets) if (p.Blinks && p.IsAt) p.Refresh(); }

    public void OnDemoChanged() => Raise(nameof(CanEditLink));

    public void Relocalize()
    {
        OnControllerChanged();
        Raise(nameof(LimitText));
        foreach (var p in Presets) p.Relocalize();
        foreach (var l in Log) l.Relocalize();
    }

    public void Dispose()
    {
        _toastTimer.Stop();
        Controller.Dispose();
    }
}
