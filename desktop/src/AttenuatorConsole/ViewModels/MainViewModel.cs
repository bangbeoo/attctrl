using System.Collections.ObjectModel;
using System.IO;
using System.Windows;
using System.Windows.Input;
using System.Windows.Threading;
using AttenuatorConsole.Core.Config;
using AttenuatorConsole.Core.Protocol;
using AttenuatorConsole.Services;
using AttenuatorConsole.Views;

namespace AttenuatorConsole.ViewModels;

/// <summary>Marker item for the "+ Add attenuator" tile.</summary>
public sealed class AddTile
{
    public static AddTile Instance { get; } = new();
}

public sealed class MainViewModel : ObservableObject
{
    public static string AppDataDir => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "AttenuatorConsole");
    public static string AutosavePath => Path.Combine(AppDataDir, "autosave.xml");

    private readonly DispatcherTimer _blink = new() { Interval = TimeSpan.FromMilliseconds(450) };
    private readonly DispatcherTimer _clock = new() { Interval = TimeSpan.FromSeconds(1) };
    private readonly DispatcherTimer _autosave = new() { Interval = TimeSpan.FromMilliseconds(600) };
    private int _layout = 3;
    private bool _demo;
    private bool _blinkPhase;
    private string? _filePath;
    private string _fileLabel = "";
    private DeviceViewModel? _maximized;
    private int _demoSeed;

    public MainViewModel(bool persist = true)
    {
        Persist = persist;
        _blink.Tick += (_, _) => { BlinkPhase = !BlinkPhase; foreach (var d in Devices) d.OnBlink(); };
        _clock.Tick += (_, _) => Raise(nameof(Clock));
        _autosave.Tick += (_, _) => { _autosave.Stop(); SaveAutosave(); };
        _blink.Start(); _clock.Start();

        Loc.Instance.LanguageChanged += () =>
        {
            foreach (var d in Devices) d.Relocalize();
            RefreshPorts();
            UpdateFileLabel();
            Raise(nameof(Language));
            ScheduleAutosave();
        };

        AddDeviceCommand = new RelayCommand(AddDevice);
        ConnectAllCommand = new RelayCommand(() => { foreach (var d in Devices) d.Connect(); });
        DisconnectAllCommand = new RelayCommand(DisconnectAll);
        OpenCommand = new RelayCommand(OpenXml);
        SaveCommand = new RelayCommand(() => SaveXml(Keyboard.Modifiers.HasFlag(ModifierKeys.Shift)));
        SaveAsCommand = new RelayCommand(() => SaveXml(true));
        ProtocolCommand = new RelayCommand(OpenProtocol);
        RefreshPortsCommand = new RelayCommand(RefreshPorts);
        SetLayoutCommand = new RelayCommand(p => Layout = Convert.ToInt32(p, System.Globalization.CultureInfo.InvariantCulture));
    }

    public bool Persist { get; }
    internal bool RefreshingPorts { get; private set; }
    public ProtocolSettings Protocol { get; private set; } = new();
    public ObservableCollection<DeviceViewModel> Devices { get; } = [];
    /// <summary>Devices + the add tile (when the last row has room).</summary>
    public ObservableCollection<object> Tiles { get; } = [];
    public ObservableCollection<PortItem> Ports { get; } = [];

    public ICommand AddDeviceCommand { get; }
    public ICommand ConnectAllCommand { get; }
    public ICommand DisconnectAllCommand { get; }
    public ICommand OpenCommand { get; }
    public ICommand SaveCommand { get; }
    public ICommand SaveAsCommand { get; }
    public ICommand ProtocolCommand { get; }
    public ICommand RefreshPortsCommand { get; }
    public ICommand SetLayoutCommand { get; }

    public Window? Owner { get; set; }

    public string Clock => DateTime.Now.ToString("HH:mm:ss");

    public bool BlinkPhase { get => _blinkPhase; private set => Set(ref _blinkPhase, value); }

    public int Layout
    {
        get => _layout;
        set
        {
            value = Math.Clamp(value, 1, 4);
            if (!Set(ref _layout, value)) return;
            if (_maximized != null) ToggleMaximize(_maximized);
            RebuildTiles();
            ScheduleAutosave();
        }
    }

    public string Language
    {
        get => Loc.Instance.Lang;
        set => Loc.Instance.Lang = value;
    }

    public bool Demo
    {
        get => _demo;
        set
        {
            if (_demo == value) return;
            DisconnectAll();
            _demo = value;
            Raise();
            foreach (var d in Devices) d.OnDemoChanged();
        }
    }

    public DeviceViewModel? Maximized
    {
        get => _maximized;
        private set { Set(ref _maximized, value); Raise(nameof(IsMaximizedView)); }
    }
    public bool IsMaximizedView => _maximized != null;

    public string FileLabel { get => _fileLabel; private set => Set(ref _fileLabel, value); }

    internal int NextDemoStart() => new[] { 4000, 1200, 8000, 2600, 6100 }[_demoSeed++ % 5];

    // ------------------------------------------------------------------ devices

    public void Load(AppConfig cfg)
    {
        foreach (var d in Devices) d.Dispose();
        Devices.Clear();
        Protocol = cfg.Protocol;
        Loc.Instance.Lang = cfg.Language;
        _layout = cfg.Layout;
        Raise(nameof(Layout));
        Maximized = null;
        RefreshPorts(cfg.Devices.Select(d => d.Port));
        foreach (var dc in cfg.Devices) Devices.Add(new DeviceViewModel(this, dc));
        Renumber();
        RebuildTiles();
        Raise(nameof(Language));
    }

    public AppConfig ToConfig()
    {
        var c = new AppConfig { Language = Loc.Instance.Lang, Layout = Layout, Protocol = Protocol };
        c.Devices.AddRange(Devices.Select(d => d.Config));
        return c;
    }

    private void AddDevice()
    {
        var cfg = new DeviceConfig { Name = $"LINE {Devices.Count + 1}" };
        var used = Devices.Select(d => d.Config.Port).ToHashSet(StringComparer.OrdinalIgnoreCase);
        cfg.Port = Ports.FirstOrDefault(p => p.Name != "" && !used.Contains(p.Name))?.Name ?? "";
        Devices.Add(new DeviceViewModel(this, cfg));
        Renumber();
        RebuildTiles();
        ScheduleAutosave();
    }

    public void RemoveDevice(DeviceViewModel d)
    {
        if (MessageBox.Show(Owner!, Loc.T("confirmDel", d.Name), Loc.T("appTitle"), MessageBoxButton.OKCancel, MessageBoxImage.Question)
            != MessageBoxResult.OK) return;
        if (Maximized == d) ToggleMaximize(d);
        d.Dispose();
        Devices.Remove(d);
        Renumber();
        RebuildTiles();
        ScheduleAutosave();
    }

    public void ToggleMaximize(DeviceViewModel d)
    {
        if (Maximized == d) { d.IsMaximized = false; Maximized = null; }
        else
        {
            if (Maximized != null) Maximized.IsMaximized = false;
            d.IsMaximized = true;
            Maximized = d;
        }
    }

    private void DisconnectAll() { foreach (var d in Devices) if (d.IsConnected) d.Controller.Disconnect(); }

    private void Renumber() { for (int i = 0; i < Devices.Count; i++) Devices[i].Index = i; }

    private void RebuildTiles()
    {
        Tiles.Clear();
        foreach (var d in Devices) Tiles.Add(d);
        if (Devices.Count == 0 || Devices.Count % Layout != 0) Tiles.Add(AddTile.Instance);
    }

    public void RefreshPorts() => RefreshPorts([]);

    private void RefreshPorts(IEnumerable<string> extra)
    {
        var list = new List<PortItem> { new("", Loc.T("choosePort")) };
        var found = PortService.GetPorts();
        list.AddRange(found);
        foreach (var name in Devices.Select(d => d.Config.Port).Concat(extra))
            if (!string.IsNullOrEmpty(name) && !list.Any(p => p.Name.Equals(name, StringComparison.OrdinalIgnoreCase)))
                list.Add(new PortItem(name, name + "  (?)"));
        RefreshingPorts = true;
        try
        {
            Ports.Clear();
            foreach (var p in list) Ports.Add(p);
        }
        finally { RefreshingPorts = false; }
        foreach (var d in Devices) d.SyncPortFromConfig();
    }

    public void OpenSettings(DeviceViewModel d)
    {
        var w = new SettingsWindow(d) { Owner = Owner };
        w.ShowDialog();
    }

    private void OpenProtocol()
    {
        var w = new ProtocolWindow(Protocol) { Owner = Owner };
        if (w.ShowDialog() != true) return;
        Protocol = w.Result!;
        foreach (var d in Devices) d.Controller.RestartPolling();
        ScheduleAutosave();
    }

    // ------------------------------------------------------------------ files

    public void ScheduleAutosave()
    {
        if (!Persist) return;
        _autosave.Stop();
        _autosave.Start();
        UpdateFileLabel(dirty: true);
    }

    public void SaveAutosave()
    {
        if (!Persist) return;
        try { ConfigXml.Save(ToConfig(), AutosavePath); } catch { /* best effort */ }
    }

    public void LoadStartup(string? path)
    {
        AppConfig cfg;
        try
        {
            if (path != null) { cfg = ConfigXml.Load(path); _filePath = Path.GetFullPath(path); }
            else if (Persist && File.Exists(AutosavePath)) cfg = ConfigXml.Load(AutosavePath);
            else cfg = AppConfig.CreateDefault();
        }
        catch { cfg = AppConfig.CreateDefault(); }
        Load(cfg);
        UpdateFileLabel();
    }

    private void OpenXml()
    {
        var dlg = new Microsoft.Win32.OpenFileDialog { Filter = Loc.T("xmlFilter") };
        if (dlg.ShowDialog(Owner) != true) return;
        try
        {
            var cfg = ConfigXml.Load(dlg.FileName);
            DisconnectAll();
            Load(cfg);
            _filePath = dlg.FileName;
            UpdateFileLabel();
            SaveAutosave();
        }
        catch (Exception ex)
        {
            MessageBox.Show(Owner!, Loc.T("badXml", ex.Message), Loc.T("appTitle"), MessageBoxButton.OK, MessageBoxImage.Warning);
        }
    }

    private void SaveXml(bool saveAs)
    {
        if (saveAs || _filePath == null)
        {
            var dlg = new Microsoft.Win32.SaveFileDialog
            {
                Filter = Loc.T("xmlFilter"),
                FileName = _filePath != null ? Path.GetFileName(_filePath) : "attenuator_config.xml",
            };
            if (dlg.ShowDialog(Owner) != true) return;
            _filePath = dlg.FileName;
        }
        try
        {
            ConfigXml.Save(ToConfig(), _filePath);
            SaveAutosave();
            FileLabel = $"{Path.GetFileName(_filePath)} ✓ {DateTime.Now:HH:mm:ss}";
        }
        catch (Exception ex)
        {
            MessageBox.Show(Owner!, ex.Message, Loc.T("appTitle"), MessageBoxButton.OK, MessageBoxImage.Warning);
        }
    }

    private void UpdateFileLabel(bool dirty = false) =>
        FileLabel = _filePath == null ? Loc.T("notSaved") : Path.GetFileName(_filePath) + (dirty ? " •" : "");

    public void Shutdown()
    {
        _autosave.Stop();
        SaveAutosave();
        foreach (var d in Devices) d.Dispose();
    }
}
