using System.Globalization;
using System.Windows;
using AttenuatorConsole.Services;
using AttenuatorConsole.ViewModels;

namespace AttenuatorConsole.Views;

public partial class SettingsWindow : Window
{
    private readonly DeviceViewModel _d;

    public SettingsWindow(DeviceViewModel d)
    {
        InitializeComponent();
        _d = d;
        WindowChrome11.ApplyDark(this);
        Title = Loc.T("settingsTitle", d.Name);

        foreach (var cb in new[] { DataBits, Parity, StopBits, Flow })
        {
            cb.DisplayMemberPath = "Value";
            cb.SelectedValuePath = "Key";
        }
        DataBits.ItemsSource = new[] { Kv(7, "7"), Kv(8, "8") };
        Parity.ItemsSource = new[] { Kv("none", Loc.T("parityNone")), Kv("even", Loc.T("parityEven")), Kv("odd", Loc.T("parityOdd")) };
        StopBits.ItemsSource = new[] { Kv(1, "1"), Kv(2, "2") };
        Flow.ItemsSource = new[] { Kv("none", Loc.T("flowNone")), Kv("hardware", Loc.T("flowHw")) };

        var c = d.Config;
        DataBits.SelectedValue = c.DataBits;
        Parity.SelectedValue = c.Parity;
        StopBits.SelectedValue = c.StopBits;
        Flow.SelectedValue = c.FlowControl;
        MinBox.Text = c.MinPos.ToString(CultureInfo.InvariantCulture);
        MaxBox.Text = c.MaxPos.ToString(CultureInfo.InvariantCulture);
        HomeBtn.IsEnabled = d.IsConnected;
    }

    private static KeyValuePair<object, string> Kv(object k, string v) => new(k, v);

    private void Save_Click(object sender, RoutedEventArgs e)
    {
        if (!int.TryParse(MinBox.Text.Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out var mn) ||
            !int.TryParse(MaxBox.Text.Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out var mx) || mx <= mn)
        {
            MessageBox.Show(this, Loc.T("maxGtMin"), Title, MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }
        var c = _d.Config;
        c.DataBits = (int)(DataBits.SelectedValue ?? 8);
        c.Parity = (string)(Parity.SelectedValue ?? "none");
        c.StopBits = (int)(StopBits.SelectedValue ?? 1);
        c.FlowControl = (string)(Flow.SelectedValue ?? "none");
        c.MinPos = mn;
        c.MaxPos = mx;
        _d.ApplyLimits();
        DialogResult = true;
    }

    private void Home_Click(object sender, RoutedEventArgs e)
    {
        if (MessageBox.Show(this, Loc.T("homeConfirm", _d.Name), "HOME", MessageBoxButton.OKCancel, MessageBoxImage.Warning) != MessageBoxResult.OK)
            return;
        _d.Home();
        DialogResult = false;
    }
}
