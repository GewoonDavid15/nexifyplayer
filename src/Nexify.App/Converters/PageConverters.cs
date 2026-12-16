using System.Globalization;
using System.IO;
using System.Windows.Data;
using Nexify.App.Localization;

namespace Nexify.App.Converters;

/// <summary>True when the bound value equals the parameter (enum name or number); ConvertBack gives the parameter when checked.
/// For segmented RadioButtons bound to an enum or int setting.</summary>
public sealed class EqualsConverter : IValueConverter
{
    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
        => value is not null && parameter is not null
           && string.Equals(value.ToString(), parameter.ToString(), StringComparison.OrdinalIgnoreCase);

    public object? ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        if (value is not true || parameter is null) return Binding.DoNothing;
        var text = parameter.ToString()!;
        if (targetType.IsEnum) return Enum.Parse(targetType, text, ignoreCase: true);
        if (targetType == typeof(int)) return int.Parse(text, CultureInfo.InvariantCulture);
        return text;
    }
}

/// <summary>File name with extension of a path.</summary>
public sealed class FileNameConverter : IValueConverter
{
    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
        => value is string path ? Path.GetFileName(path) : string.Empty;

    public object? ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture)
        => throw new NotSupportedException();
}

/// <summary>Containing folder (full path) of a file path.</summary>
public sealed class FolderPathConverter : IValueConverter
{
    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
        => value is string path ? Path.GetDirectoryName(path) ?? string.Empty : string.Empty;

    public object? ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture)
        => throw new NotSupportedException();
}

/// <summary>[DateTimeOffset (UTC), any language-dependent value]: local date and time in the UI language,
/// e.g. "8 Dec 2026, 14:05". The second binding only makes the text refresh after a language switch.</summary>
public sealed class LocalDateTimeConverter : IMultiValueConverter
{
    public object Convert(object?[] values, Type targetType, object? parameter, CultureInfo culture)
    {
        if (values.Length == 0 || values[0] is not DateTimeOffset at) return string.Empty;
        var ui = UiCulture();
        return at.ToLocalTime().ToString("d MMM yyyy, HH:mm", ui).Replace(".", string.Empty, StringComparison.Ordinal);
    }

    public object[] ConvertBack(object? value, Type[] targetTypes, object? parameter, CultureInfo culture)
        => throw new NotSupportedException();

    private static CultureInfo UiCulture()
    {
        try
        {
            return LocProxy.Instance.Service?.CurrentCode is { Length: > 0 } code ? CultureInfo.GetCultureInfo(code) : CultureInfo.CurrentUICulture;
        }
        catch (CultureNotFoundException)
        {
            return CultureInfo.CurrentUICulture;
        }
    }
}

/// <summary>Formats an int with a localization key that has one placeholder: ConverterParameter is the key.</summary>
public sealed class LocFormatConverter : IMultiValueConverter
{
    public object Convert(object?[] values, Type targetType, object? parameter, CultureInfo culture)
    {
        if (parameter is not string key || values.Length == 0 || values[0] is null) return string.Empty;
        return LocProxy.Instance.Service?.Format(key, values[0]!) ?? key;
    }

    public object[] ConvertBack(object? value, Type[] targetTypes, object? parameter, CultureInfo culture)
        => throw new NotSupportedException();
}
