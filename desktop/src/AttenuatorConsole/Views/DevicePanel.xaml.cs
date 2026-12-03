using System.Collections.Specialized;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using AttenuatorConsole.ViewModels;

namespace AttenuatorConsole.Views;

public partial class DevicePanel : UserControl
{
    /// <summary>Panels wider than this put the info column next to the controls.</summary>
    private const double WideThreshold = 900;

    public static readonly DependencyProperty LogHeightProperty =
        DependencyProperty.Register(nameof(LogHeight), typeof(double), typeof(DevicePanel), new PropertyMetadata(140.0));

    public double LogHeight { get => (double)GetValue(LogHeightProperty); set => SetValue(LogHeightProperty, value); }

    private INotifyCollectionChanged? _log;
    private bool? _wide;

    public DevicePanel()
    {
        InitializeComponent();
        SizeChanged += (_, _) => Arrange();
        DataContextChanged += (_, _) => HookLog();
    }

    private void HookLog()
    {
        if (_log != null) _log.CollectionChanged -= OnLogChanged;
        _log = (DataContext as DeviceViewModel)?.Log;
        if (_log != null) _log.CollectionChanged += OnLogChanged;
        ScrollLogToEnd();
    }

    private void OnLogChanged(object? s, NotifyCollectionChangedEventArgs e)
    {
        if (e.Action == NotifyCollectionChangedAction.Add) ScrollLogToEnd();
    }

    private bool _scrollPending;

    /// <summary>
    /// Scroll to the newest line once the UI is idle. ScrollIntoView forces a synchronous layout,
    /// so calling it for every line (inside layout / dispatcher callbacks) can recurse; coalesce instead.
    /// </summary>
    private void ScrollLogToEnd()
    {
        if (_scrollPending) return;
        _scrollPending = true;
        Dispatcher.BeginInvoke(DispatcherPriority.ContextIdle, () =>
        {
            _scrollPending = false;
            if (!IsLoaded || LogList.Items.Count == 0) return;
            if (VisualTreeHelper.GetChildrenCount(LogList) > 0 &&
                VisualTreeHelper.GetChild(LogList, 0) is Border b && b.Child is ScrollViewer sv)
                sv.ScrollToEnd();
            else
                LogList.ScrollIntoView(LogList.Items[^1]);
        });
    }

    private void Arrange()
    {
        bool wide = ActualWidth >= WideThreshold;
        LogHeight = ActualHeight > 900 ? 220 : ActualHeight > 720 ? 150 : 110;
        if (_wide == wide) return;
        _wide = wide;
        if (wide)
        {
            Body.ColumnDefinitions[0].Width = new GridLength(1, GridUnitType.Star);
            Body.ColumnDefinitions[1].Width = new GridLength(1.25, GridUnitType.Star);
            Grid.SetRow(Ctrl, 0); Grid.SetColumn(Ctrl, 1); Grid.SetRowSpan(Ctrl, 2);
            Grid.SetRowSpan(Info, 2);
            Ctrl.Margin = new Thickness(14, 0, 0, 0);
        }
        else
        {
            Body.ColumnDefinitions[0].Width = new GridLength(1, GridUnitType.Star);
            Body.ColumnDefinitions[1].Width = new GridLength(0);
            Grid.SetRow(Ctrl, 1); Grid.SetColumn(Ctrl, 0); Grid.SetRowSpan(Ctrl, 1);
            Grid.SetRowSpan(Info, 1);
            Ctrl.Margin = new Thickness(0, 10, 0, 0);
        }
    }

    private void NameBox_KeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key is Key.Enter or Key.Escape) { Keyboard.ClearFocus(); FocusManager.SetFocusedElement(FocusManager.GetFocusScope(this), null); }
    }

    /// <summary>Enter in a numeric box commits the value.</summary>
    private void Commit_KeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key != Key.Enter || sender is not TextBox tb) return;
        tb.GetBindingExpression(TextBox.TextProperty)?.UpdateSource();
        tb.SelectAll();
        e.Handled = true;
    }
}
