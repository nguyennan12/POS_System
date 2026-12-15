using System.Globalization;
using System.Windows.Data;

namespace POS.WinUI.Converters;

/// <summary>API instants are displayed in the workstation's local time; expiry dates stay calendar dates.</summary>
public sealed class WorkspaceDateConverter : IValueConverter
{
    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture) => value switch
    {
        DateTimeOffset instant => instant.LocalDateTime.ToString("dd/MM/yyyy HH:mm", culture),
        DateTime instant => (instant.Kind == DateTimeKind.Unspecified ? DateTime.SpecifyKind(instant, DateTimeKind.Utc) : instant).ToLocalTime().ToString("dd/MM/yyyy HH:mm", culture),
        DateOnly date => date.ToString("dd/MM/yyyy", culture),
        _ => ""
    };
    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) => Binding.DoNothing;
}
