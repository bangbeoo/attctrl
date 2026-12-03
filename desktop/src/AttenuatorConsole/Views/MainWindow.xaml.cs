using System.Windows;
using System.Windows.Input;
using AttenuatorConsole.Services;
using AttenuatorConsole.ViewModels;

namespace AttenuatorConsole.Views;

public partial class MainWindow : Window
{
    private WindowState _prevState;
    private bool _fullscreen;

    public MainWindow(MainViewModel vm)
    {
        InitializeComponent();
        DataContext = vm;
        vm.Owner = this;
        WindowChrome11.ApplyDark(this);
        Closed += (_, _) => vm.Shutdown();
        PreviewKeyDown += (_, e) =>
        {
            if (e.Key == Key.F11) { ToggleFullscreen(); e.Handled = true; }
            else if (e.Key == Key.Escape && _fullscreen) { ToggleFullscreen(); e.Handled = true; }
        };
    }

    private void Fullscreen_Click(object sender, RoutedEventArgs e) => ToggleFullscreen();

    private void ToggleFullscreen()
    {
        _fullscreen = !_fullscreen;
        if (_fullscreen)
        {
            _prevState = WindowState;
            WindowStyle = WindowStyle.None;
            WindowState = WindowState.Normal;   // re-maximise so the taskbar is covered
            WindowState = WindowState.Maximized;
        }
        else
        {
            WindowStyle = WindowStyle.SingleBorderWindow;
            WindowState = _prevState;
        }
    }
}
