using System.Globalization;
using System.Windows;

namespace Scada.UI.Services;

/// <summary>Một ngôn ngữ giao diện.</summary>
public sealed record LanguageOption(string Code, string Name)
{
    public override string ToString() => Name;
}

/// <summary>
/// Đa ngôn ngữ: chuỗi nằm trong Resources/Lang/{vi,en,ko}.xaml. XAML dùng {DynamicResource Khóa},
/// code dùng Loc.T("Khóa"). Đổi ngôn ngữ = thay ResourceDictionary, giao diện đổi ngay.
/// </summary>
public static class Loc
{
    public static IReadOnlyList<LanguageOption> Languages { get; } =
    [
        new("vi", "Tiếng Việt"),
        new("en", "English"),
        new("ko", "한국어"),
    ];

    public static string Current { get; private set; } = "vi";

    public static void Apply(string? code)
    {
        code = Languages.Any(l => l.Code == code) ? code! : "vi";
        var app = Application.Current;
        if (app is null) return;
        var merged = app.Resources.MergedDictionaries;
        var old = merged.FirstOrDefault(d => d.Source?.OriginalString.Contains("/Lang/", StringComparison.OrdinalIgnoreCase) == true);
        var fresh = new ResourceDictionary { Source = new Uri($"pack://application:,,,/Resources/Lang/{code}.xaml", UriKind.Absolute) };
        if (old is null) merged.Add(fresh);
        else merged[merged.IndexOf(old)] = fresh;
        Current = code;
    }

    /// <summary>Chuỗi theo khóa; không có thì trả về chính khóa.</summary>
    public static string T(string key) => Application.Current?.TryFindResource(key) as string ?? key;

    public static string F(string key, params object?[] args) =>
        string.Format(CultureInfo.InvariantCulture, T(key), args);
}
