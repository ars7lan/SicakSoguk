using System.Globalization;
using SicakSoguk.Shared;

namespace SicakSoguk.Maui.Converters;

public sealed class InitialLetterConverter : IValueConverter
{
    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        if (value is string s && !string.IsNullOrWhiteSpace(s))
        {
            return s.Trim()[0].ToString().ToUpper(culture);
        }
        return "?";
    }

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture)
        => throw new NotSupportedException();
}

public sealed class InverseBoolConverter : IValueConverter
{
    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
        => value is bool b && !b;

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture)
        => value is bool b && !b;
}

public sealed class NullToBoolConverter : IValueConverter
{
    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
        => value is not null;

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture)
        => throw new NotSupportedException();
}

public sealed class DifficultyToLabelConverter : IValueConverter
{
    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        return value switch
        {
            Difficulty.Easy => "Kolay",
            Difficulty.Medium => "Orta",
            Difficulty.Hard => "Zor (7 Adım)",
            Difficulty.ExtraHard => "Samsun",
            _ => "Orta"
        };
    }

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture)
        => throw new NotSupportedException();
}

public sealed class OpenModeToBluffLabelConverter : IValueConverter
{
    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        bool openMode = value is bool b && b;
        return openMode ? "Açık Sıcaklık" : "Blöf Modu";
    }

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture)
        => throw new NotSupportedException();
}

public sealed class TemperatureToColorConverter : IValueConverter
{
    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        return value switch
        {
            Temperature.Ice => Color.FromArgb("#0284C7"),
            Temperature.Cool => Color.FromArgb("#0D9488"),
            Temperature.Warm => Color.FromArgb("#EAB308"),
            Temperature.Hot => Color.FromArgb("#F97316"),
            Temperature.VeryHot => Color.FromArgb("#DC2626"),
            Temperature.Exact => Color.FromArgb("#16A34A"),
            _ => Color.FromArgb("#E4E2DD")
        };
    }

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture)
        => throw new NotSupportedException();
}

public sealed class TemperatureToTextColorConverter : IValueConverter
{
    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        return value switch
        {
            Temperature.Warm => Color.FromArgb("#1C1917"),
            null => Color.FromArgb("#1C1917"),
            _ => Color.FromArgb("#FFFFFF")
        };
    }

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture)
        => throw new NotSupportedException();
}

public sealed class TemperatureToLabelConverter : IValueConverter
{
    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        return value switch
        {
            Temperature.Ice => "Buz Gibi",
            Temperature.Cool => "Soğuk",
            Temperature.Warm => "Ilık",
            Temperature.Hot => "Sıcak",
            Temperature.VeryHot => "Çok Sıcak!",
            Temperature.Exact => "Tam İsabet!",
            _ => "Gizli Seçim"
        };
    }

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture)
        => throw new NotSupportedException();
}

public sealed class SegmentedMatchBackgroundConverter : IValueConverter
{
    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        if (value is null || parameter is null)
            return Colors.Transparent;

        bool isSelected = string.Equals(value.ToString(), parameter.ToString(), StringComparison.OrdinalIgnoreCase);
        return isSelected ? Color.FromArgb("#1C1917") : Colors.Transparent;
    }

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture)
        => throw new NotSupportedException();
}

public sealed class SegmentedMatchTextColorConverter : IValueConverter
{
    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        if (value is null || parameter is null)
            return Color.FromArgb("#57534E");

        bool isSelected = string.Equals(value.ToString(), parameter.ToString(), StringComparison.OrdinalIgnoreCase);
        return isSelected ? Color.FromArgb("#FFFFFF") : Color.FromArgb("#57534E");
    }

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture)
        => throw new NotSupportedException();
}

public sealed class BluffToggleTrackColorConverter : IValueConverter
{
    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        bool isBluff = value is bool b && b;
        return isBluff ? Color.FromArgb("#E85D3F") : Color.FromArgb("#E4E2DD");
    }

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture)
        => throw new NotSupportedException();
}

public sealed class BluffToggleKnobAlignmentConverter : IValueConverter
{
    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        bool isBluff = value is bool b && b;
        return isBluff ? LayoutOptions.End : LayoutOptions.Start;
    }

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture)
        => throw new NotSupportedException();
}

public sealed class SelectedNodeStrokeConverter : IMultiValueConverter
{
    public object Convert(object[] values, Type targetType, object parameter, CultureInfo culture)
    {
        if (values.Length >= 2 && values[0] is string nodeId && values[1] is string selectedId && nodeId == selectedId)
        {
            return new SolidColorBrush(Color.FromArgb("#E85D3F"));
        }
        return new SolidColorBrush(Color.FromArgb("#1C1917"));
    }

    public object[] ConvertBack(object value, Type[] targetTypes, object parameter, CultureInfo culture)
        => throw new NotSupportedException();
}

public sealed class SelectedNodeBackgroundConverter : IMultiValueConverter
{
    public object Convert(object[] values, Type targetType, object parameter, CultureInfo culture)
    {
        if (values.Length >= 2 && values[0] is string nodeId && values[1] is string selectedId && nodeId == selectedId)
        {
            return Color.FromArgb("#FFEDE9");
        }
        return Color.FromArgb("#FFFFFF");
    }

    public object[] ConvertBack(object value, Type[] targetTypes, object parameter, CultureInfo culture)
        => throw new NotSupportedException();
}

public sealed class IsRivalMaskedMultiConverter : IMultiValueConverter
{
    public object Convert(object[] values, Type targetType, object parameter, CultureInfo culture)
    {
        if (values.Length >= 3 &&
            values[0] is string rowUserId &&
            values[1] is string currentUserId &&
            values[2] is bool openTemperatureMode)
        {
            bool isMasked = rowUserId != currentUserId && !openTemperatureMode;
            bool invert = parameter is string p && string.Equals(p, "Invert", StringComparison.OrdinalIgnoreCase);
            return invert ? !isMasked : isMasked;
        }
        return false;
    }

    public object[] ConvertBack(object value, Type[] targetTypes, object parameter, CultureInfo culture)
        => throw new NotSupportedException();
}

public sealed class CountdownWarningBackgroundConverter : IValueConverter
{
    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        if (value is int seconds && seconds <= 5)
        {
            return Color.FromArgb("#FFEDE9");
        }
        return Color.FromArgb("#FFFFFF");
    }

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture)
        => throw new NotSupportedException();
}

public sealed class CountdownWarningTextColorConverter : IValueConverter
{
    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        if (value is int seconds && seconds <= 5)
        {
            return Color.FromArgb("#DC2626");
        }
        return Color.FromArgb("#1C1917");
    }

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture)
        => throw new NotSupportedException();
}

public sealed class CountdownWarningBrushConverter : IValueConverter
{
    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        if (value is int seconds && seconds <= 5)
        {
            return new SolidColorBrush(Color.FromArgb("#DC2626"));
        }
        return new SolidColorBrush(Color.FromArgb("#1C1917"));
    }

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture)
        => throw new NotSupportedException();
}
