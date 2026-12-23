using System.Globalization;
using System.Windows;
using System.Windows.Data;

namespace IRLMMO.GameEditor;

internal sealed class DecimalEntry : IValueConverter
{
    internal static readonly DecimalEntry Instance = new();

    public object Convert(object value, Type targetType, object parameter, CultureInfo culture) =>
        (value as decimal? ?? parameter as decimal?)?.ToString("0.##", CultureInfo.CurrentCulture) ?? "";

    public object? ConvertBack(object value, Type targetType, object parameter, CultureInfo culture)
    {
        var text = ((string)value).Trim().Replace(',', '.');
        if (text.Length == 0)
            return Nullable.GetUnderlyingType(targetType) is null ? Binding.DoNothing : null;
        if (text is "-" or "+" || text.EndsWith('.'))
            return Binding.DoNothing;
        var dot = text.IndexOf('.');
        if ((dot < 0 || text.Length - dot <= 3) &&
            decimal.TryParse(text, NumberStyles.AllowLeadingSign | NumberStyles.AllowDecimalPoint,
                CultureInfo.InvariantCulture, out var number))
            return parameter is decimal fallback && number == fallback ? null : number;
        return DependencyProperty.UnsetValue;
    }
}
