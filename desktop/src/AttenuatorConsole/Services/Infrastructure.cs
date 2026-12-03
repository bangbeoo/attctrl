using System.ComponentModel;
using System.IO.Ports;
using System.Management;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Input;
using System.Windows.Interop;
using AttenuatorConsole.Core.Localization;

namespace AttenuatorConsole.Services;

public abstract class ObservableObject : INotifyPropertyChanged
{
    public event PropertyChangedEventHandler? PropertyChanged;

    protected void Raise([CallerMemberName] string? name = null) =>
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));

    protected bool Set<T>(ref T field, T value, [CallerMemberName] string? name = null)
    {
        if (EqualityComparer<T>.Default.Equals(field, value)) return false;
        field = value;
        Raise(name);
        return true;
    }
}

public sealed class RelayCommand(Action<object?> run, Func<object?, bool>? can = null) : ICommand
{
    public RelayCommand(Action run, Func<bool>? can = null) : this(_ => run(), can == null ? null : _ => can()) { }

    public event EventHandler? CanExecuteChanged
    {
        add => CommandManager.RequerySuggested += value;
        remove => CommandManager.RequerySuggested -= value;
    }
    public bool CanExecute(object? p) => can?.Invoke(p) ?? true;
    public void Execute(object? p) => run(p);
}

/// <summary>Bindable localisation: {Binding [key], Source={x:Static svc:Loc.Instance}}.</summary>
public sealed class Loc : INotifyPropertyChanged
{
    public static Loc Instance { get; } = new();
    private string _lang = Strings.English;

    public event PropertyChangedEventHandler? PropertyChanged;
    /// <summary>Raised after the language changed (for view models with computed text).</summary>
    public event Action? LanguageChanged;

    public string Lang
    {
        get => _lang;
        set
        {
            value = Strings.Normalize(value);
            if (_lang == value) return;
            _lang = value;
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs("Item[]"));
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Lang)));
            LanguageChanged?.Invoke();
        }
    }

    public string this[string key] => Strings.Get(_lang, key);
    public static string T(string key, params object?[] args) => Strings.Get(Instance._lang, key, args);
}

public sealed record PortItem(string Name, string Display)
{
    public override string ToString() => Display;
}

/// <summary>Lists COM ports with their Windows friendly names (e.g. "COM3 — USB Serial Port").</summary>
public static partial class PortService
{
    public static List<PortItem> GetPorts()
    {
        var names = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        try { foreach (var n in SerialPort.GetPortNames()) names[n] = n; } catch { /* no ports */ }
        try
        {
            using var s = new ManagementObjectSearcher("SELECT Caption FROM Win32_PnPEntity WHERE Caption LIKE '%(COM%'");
            foreach (var o in s.Get())
            {
                var cap = o["Caption"] as string;
                if (cap == null) continue;
                var m = ComRegex().Match(cap);
                if (!m.Success) continue;
                var friendly = cap.Replace(m.Value, "").Trim();
                names[m.Groups[1].Value] = $"{m.Groups[1].Value} — {friendly}";
            }
        }
        catch { /* WMI unavailable: plain names are fine */ }
        return names.OrderBy(k => PortNumber(k.Key)).ThenBy(k => k.Key)
                    .Select(k => new PortItem(k.Key, k.Value)).ToList();
    }

    private static int PortNumber(string n) => int.TryParse(n.AsSpan(3), out var v) ? v : int.MaxValue;

    [GeneratedRegex(@"\((COM\d+)\)")]
    private static partial Regex ComRegex();
}

public static class WindowChrome11
{
    [DllImport("dwmapi.dll")]
    private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int value, int size);

    /// <summary>Dark title bar (Windows 10 20H1+ / Windows 11) + rounded corners.</summary>
    public static void ApplyDark(Window w)
    {
        w.SourceInitialized += (_, _) =>
        {
            try
            {
                var h = new WindowInteropHelper(w).Handle;
                int on = 1;
                DwmSetWindowAttribute(h, 20, ref on, sizeof(int));        // DWMWA_USE_IMMERSIVE_DARK_MODE
                int caption = 0x00211A14;                                   // COLORREF (BGR) of #141A21
                DwmSetWindowAttribute(h, 35, ref caption, sizeof(int));    // DWMWA_CAPTION_COLOR (Win11)
            }
            catch { /* older Windows */ }
        };
    }
}
