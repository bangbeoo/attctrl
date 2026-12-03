using System.Windows;
using System.Windows.Controls;
using AttenuatorConsole.Core.Protocol;
using AttenuatorConsole.Services;

namespace AttenuatorConsole.Views;

public partial class ProtocolWindow : Window
{
    private readonly Dictionary<string, TextBox> _boxes = [];

    public ProtocolSettings? Result { get; private set; }

    public ProtocolWindow(ProtocolSettings current)
    {
        InitializeComponent();
        WindowChrome11.ApplyDark(this);
        int row = 0;
        foreach (var f in ProtocolSettings.FieldNames)
        {
            Form.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            var label = new TextBlock
            {
                Text = Loc.T("pf_" + f),
                Foreground = (System.Windows.Media.Brush)FindResource("Muted"),
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(0, 0, 10, 6),
            };
            var box = new TextBox
            {
                Height = 28,
                Margin = new Thickness(0, 0, 0, 6),
                FontFamily = (System.Windows.Media.FontFamily)FindResource("MonoFont"),
            };
            Grid.SetRow(label, row); Grid.SetRow(box, row); Grid.SetColumn(box, 1);
            Form.Children.Add(label); Form.Children.Add(box);
            _boxes[f] = box;
            row++;
        }
        Fill(current);
    }

    private void Fill(ProtocolSettings p)
    {
        foreach (var (f, box) in _boxes) box.Text = p.Get(f);
    }

    private void Reset_Click(object sender, RoutedEventArgs e) => Fill(new ProtocolSettings());

    private void Save_Click(object sender, RoutedEventArgs e)
    {
        var p = new ProtocolSettings();
        foreach (var (f, box) in _boxes)
        {
            if (!p.TrySet(f, box.Text.Trim()))
            {
                MessageBox.Show(this, Loc.T("invalidValue", Loc.T("pf_" + f)), Title, MessageBoxButton.OK, MessageBoxImage.Warning);
                box.Focus();
                box.SelectAll();
                return;
            }
        }
        Result = p;
        DialogResult = true;
    }
}
