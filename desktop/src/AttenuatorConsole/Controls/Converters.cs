using System.Globalization;
using System.Windows;
using System.Windows.Data;

namespace AttenuatorConsole.Controls;

/// <summary>true → Visible (Invert: true → Collapsed).</summary>
public sealed class BoolToVisibility : IValueConverter
{
    public bool Invert { get; set; }
    public object Convert(object value, Type t, object p, CultureInfo c) => (value is true) ^ Invert ? Visibility.Visible : Visibility.Collapsed;
    public object ConvertBack(object value, Type t, object p, CultureInfo c) => (value is Visibility.Visible) ^ Invert;
}

/// <summary>Visible when the bound value equals the parameter (string compare).</summary>
public sealed class EqualsToVisibility : IValueConverter
{
    public object Convert(object value, Type t, object p, CultureInfo c) =>
        string.Equals(value?.ToString(), p?.ToString(), StringComparison.Ordinal) ? Visibility.Visible : Visibility.Collapsed;
    public object ConvertBack(object value, Type t, object p, CultureInfo c) => Binding.DoNothing;
}

/// <summary>Two-way bridge between an int property and a RadioButton (parameter = value).</summary>
public sealed class IntEquals : IValueConverter
{
    public object Convert(object value, Type t, object p, CultureInfo c) => value?.ToString() == p?.ToString();
    public object ConvertBack(object value, Type t, object p, CultureInfo c) =>
        value is true ? int.Parse(p.ToString()!, CultureInfo.InvariantCulture) : Binding.DoNothing;
}

/// <summary>Two-way bridge between a string property and a RadioButton (parameter = value).</summary>
public sealed class StringEquals : IValueConverter
{
    public object Convert(object value, Type t, object p, CultureInfo c) => value?.ToString() == p?.ToString();
    public object ConvertBack(object value, Type t, object p, CultureInfo c) => value is true ? p?.ToString()! : Binding.DoNothing;
}
