using System.IO;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using AttenuatorConsole.Core.Config;
using AttenuatorConsole.Services;
using AttenuatorConsole.ViewModels;
using AttenuatorConsole.Views;

namespace AttenuatorConsole;

public partial class App : Application
{
    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        DispatcherUnhandledException += OnUnhandled;

        var args = e.Args;
        int shot = Array.IndexOf(args, "--screenshot");
        if (shot >= 0)
        {
            var dir = shot + 1 < args.Length ? args[shot + 1] : "screenshots";
            _ = RunScreenshotsAsync(dir);
            return;
        }

        var vm = new MainViewModel();
        vm.LoadStartup(args.FirstOrDefault(a => a.EndsWith(".xml", StringComparison.OrdinalIgnoreCase) && File.Exists(a)));
        var w = new MainWindow(vm);
        MainWindow = w;
        w.Show();
    }

    private void OnUnhandled(object sender, DispatcherUnhandledExceptionEventArgs e)
    {
        try
        {
            Directory.CreateDirectory(MainViewModel.AppDataDir);
            File.AppendAllText(Path.Combine(MainViewModel.AppDataDir, "error.log"), $"{DateTime.Now:O}\n{e.Exception}\n\n");
        }
        catch { /* ignore */ }
        MessageBox.Show(e.Exception.Message, "Attenuator Console", MessageBoxButton.OK, MessageBoxImage.Error);
        e.Handled = true;
    }

    // ------------------------------------------------------------------ CI screenshots

    /// <summary>
    /// Renders the UI with simulated devices into PNG files and exits (used by the Windows CI build).
    /// Never touches the user's autosave.
    /// </summary>
    private async Task RunScreenshotsAsync(string dir)
    {
        int code = 0;
        var watchdog = new DispatcherTimer { Interval = TimeSpan.FromSeconds(120) };
        watchdog.Tick += (_, _) => Environment.Exit(3);
        watchdog.Start();
        try
        {
            RenderOptions.ProcessRenderMode = RenderMode.SoftwareOnly;
            Directory.CreateDirectory(dir);
            var vm = new MainViewModel(persist: false);
            vm.Load(AppConfig.CreateDefault());
            var w = new MainWindow(vm) { Width = 1600, Height = 940, WindowStartupLocation = WindowStartupLocation.Manual, Left = 0, Top = 0 };
            MainWindow = w;
            w.Show();
            vm.Demo = true;
            vm.ConnectAllCommand.Execute(null);
            await Task.Delay(2500);

            vm.Devices[0].Controller.SendRaw("POS?");
            vm.Devices[1].SetValue = "5200";
            vm.Devices[1].GoCommand.Execute(null);
            await Task.Delay(700);
            Save(w, dir, "main-en.png");

            await Task.Delay(4000);
            Loc.Instance.Lang = "vi";
            await Task.Delay(300);
            Save(w, dir, "main-vi.png");
            Loc.Instance.Lang = "en";

            vm.Layout = 1;
            await Task.Delay(600);
            Save(w, dir, "layout-1.png");

            vm.Layout = 2;
            await Task.Delay(600);
            Save(w, dir, "layout-2.png");

            vm.Layout = 3;
            vm.ToggleMaximize(vm.Devices[2]);
            await Task.Delay(600);
            Save(w, dir, "maximized.png");
            vm.ToggleMaximize(vm.Devices[2]);

            vm.Layout = 4;
            vm.AddDeviceCommand.Execute(null);
            await Task.Delay(600);
            Save(w, dir, "layout-4.png");

            var s = new SettingsWindow(vm.Devices[0]) { Owner = w };
            s.Show();
            await Task.Delay(400);
            Save(s, dir, "settings.png");
            s.Close();

            var p = new ProtocolWindow(vm.Protocol) { Owner = w };
            p.Show();
            await Task.Delay(400);
            Save(p, dir, "protocol.png");
            p.Close();

            File.WriteAllText(Path.Combine(dir, "log-line1.txt"),
                string.Join(Environment.NewLine, vm.Devices[0].Log.Select(l => $"{l.Time}  {l.Tag,-3}  {l.Text}")));
            vm.Shutdown();
        }
        catch (Exception ex)
        {
            code = 1;
            try { File.WriteAllText(Path.Combine(dir, "error.txt"), ex.ToString()); } catch { /* ignore */ }
        }
        Shutdown(code);
    }

    private static void Save(Window w, string dir, string name)
    {
        w.UpdateLayout();
        var root = (FrameworkElement)w.Content;
        if (w is MainWindow)
        {
            // CI runners have a small screen: lay the content out at a typical 1600x940 client size.
            root.Measure(new Size(1600, 940));
            root.Arrange(new Rect(0, 0, 1600, 940));
            root.UpdateLayout();
            root.Measure(new Size(1600, 940));
            root.Arrange(new Rect(0, 0, 1600, 940));
        }
        double scale = 1.0;
        int pw = (int)Math.Ceiling(root.ActualWidth * scale), ph = (int)Math.Ceiling(root.ActualHeight * scale);
        var rtb = new RenderTargetBitmap(pw, ph, 96 * scale, 96 * scale, PixelFormats.Pbgra32);
        // paint the window background first (the root element may be transparent)
        var dv = new DrawingVisual();
        using (var dc = dv.RenderOpen())
            dc.DrawRectangle(w.Background, null, new Rect(0, 0, root.ActualWidth, root.ActualHeight));
        rtb.Render(dv);
        rtb.Render(root);
        var enc = new PngBitmapEncoder();
        enc.Frames.Add(BitmapFrame.Create(rtb));
        using var fs = File.Create(Path.Combine(dir, name));
        enc.Save(fs);
    }
}
