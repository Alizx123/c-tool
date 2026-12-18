using System.Globalization;
using System.Windows;
using System.Windows.Data;
using CTool.Core;

namespace CTool.Ui;

public class RiskBrushConverter : IValueConverter
{
    public object Convert(object value, Type t, object p, CultureInfo c) => value switch
    {
        Risk.Careful => Application.Current.Resources["CarefulBrush"],
        Risk.Risky => Application.Current.Resources["RiskyBrush"],
        _ => Application.Current.Resources["SafeBrush"],
    };
    public object ConvertBack(object v, Type t, object p, CultureInfo c) => throw new NotSupportedException();
}

public class RiskTextConverter : IValueConverter
{
    public static string Text(Risk r) => r switch { Risk.Careful => L.T("خد بالك", "Careful"), Risk.Risky => L.T("خطر", "Risky"), _ => L.T("آمن", "Safe") };
    public object Convert(object value, Type t, object p, CultureInfo c) => value is Risk r ? Text(r) : "";
    public object ConvertBack(object v, Type t, object p, CultureInfo c) => throw new NotSupportedException();
}

public class BoolVisConverter : IValueConverter
{
    public bool Invert { get; set; }
    public object Convert(object value, Type t, object p, CultureInfo c) =>
        (value is true) ^ Invert ? Visibility.Visible : Visibility.Collapsed;
    public object ConvertBack(object v, Type t, object p, CultureInfo c) => throw new NotSupportedException();
}

public class TextVisConverter : IValueConverter
{
    public object Convert(object value, Type t, object p, CultureInfo c) =>
        string.IsNullOrWhiteSpace(value as string) ? Visibility.Collapsed : Visibility.Visible;
    public object ConvertBack(object v, Type t, object p, CultureInfo c) => throw new NotSupportedException();
}
