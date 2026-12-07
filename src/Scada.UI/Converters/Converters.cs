using System.Globalization;
using System.Windows;
using System.Windows.Data;
using System.Windows.Media;
using Scada.Core.Tags;
using Scada.UI.ViewModels;

namespace Scada.UI.Converters;

/// <summary>Lấy brush theo tên trong Theme.xaml.</summary>
internal static class ThemeBrush
{
    public static Brush Get(string key) =>
        Application.Current?.TryFindResource(key) as Brush ?? Brushes.Gray;
}

/// <summary>true → OnBrush (mặc định xanh), false → OffBrush (mặc định xám).</summary>
public sealed class BoolToBrushConverter : IValueConverter
{
    public string OnBrush { get; set; } = "OkBrush";
    public string OffBrush { get; set; } = "IdleBrush";

    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        ThemeBrush.Get(value is true ? OnBrush : OffBrush);

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        throw new NotSupportedException();
}

public sealed class SeverityToBrushConverter : IValueConverter
{
    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture) => value switch
    {
        AlarmSeverity.Error => ThemeBrush.Get("ErrorBrush"),
        AlarmSeverity.Warning => ThemeBrush.Get("WarnBrush"),
        _ => ThemeBrush.Get("AccentBrush"),
    };

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        throw new NotSupportedException();
}

public sealed class MachineStateToBrushConverter : IValueConverter
{
    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture) => value switch
    {
        MachineState.Running => ThemeBrush.Get("OkBrush"),
        MachineState.Error => ThemeBrush.Get("ErrorBrush"),
        MachineState.Warning => ThemeBrush.Get("WarnBrush"),
        _ => ThemeBrush.Get("IdleBrush"),
    };

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        throw new NotSupportedException();
}

/// <summary>true → Collapsed, false → Visible.</summary>
public sealed class InverseBoolToVisibilityConverter : IValueConverter
{
    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        value is true ? Visibility.Collapsed : Visibility.Visible;

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        throw new NotSupportedException();
}

/// <summary>Menu trái: RadioButton.IsChecked ⇄ MainViewModel.PageKey (ConverterParameter = khóa trang).</summary>
public sealed class PageKeyConverter : IValueConverter
{
    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        string.Equals(value as string, parameter as string, StringComparison.Ordinal);

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        value is true ? parameter ?? Binding.DoNothing : Binding.DoNothing;
}

/// <summary>Lưới tự co giãn: số cột = độ rộng ÷ độ rộng tối thiểu của thẻ (ConverterParameter, mặc định 380).</summary>
public sealed class WidthToColumnsConverter : IValueConverter
{
    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        double min = double.TryParse(parameter as string, NumberStyles.Float, CultureInfo.InvariantCulture, out var m) && m > 0 ? m : 380;
        return value is double w && w > 0 ? Math.Max(1, (int)(w / min)) : 1;
    }

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        throw new NotSupportedException();
}

/// <summary>true ⇄ false.</summary>
public sealed class InverseBoolConverter : IValueConverter
{
    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture) => value is not true;
    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) => value is not true;
}
