using Microsoft.Maui.ApplicationModel;
using Microsoft.Maui.Controls;

namespace EREAD.Helpers;

public static class AccentColorService
{
    private const string AccentPrefKey = "app_accent"; // "default" | "#RRGGBB" | "#AARRGGBB"

    public static string GetSavedAccentRaw()
        => Preferences.Default.Get(AccentPrefKey, "default");

    public static bool IsDefault()
        => string.Equals(GetSavedAccentRaw(), "default", StringComparison.OrdinalIgnoreCase);

    public static string? GetSavedAccentHexOrNull()
    {
        var raw = GetSavedAccentRaw();
        if (string.IsNullOrWhiteSpace(raw)) return null;

        raw = raw.Trim();
        if (string.Equals(raw, "default", StringComparison.OrdinalIgnoreCase)) return null;

        // нормализуем
        if (!raw.StartsWith("#")) raw = "#" + raw;
        return raw;
    }

    public static void SetDefault()
    {
        Preferences.Default.Set(AccentPrefKey, "default");
        ApplySavedAccentToResources(ThemeService.GetEffectiveThemeKey());
    }

    public static void SetAccent(string hex)
    {
        if (string.IsNullOrWhiteSpace(hex)) return;

        hex = hex.Trim();
        if (!hex.StartsWith("#")) hex = "#" + hex;

        // простая валидация: #RRGGBB или #AARRGGBB
        if (!(hex.Length == 7 || hex.Length == 9)) return;

        Preferences.Default.Set(AccentPrefKey, hex);
        ApplySavedAccentToResources(ThemeService.GetEffectiveThemeKey());
    }

    /// <summary>
    /// Применяет сохранённый акцент в ресурсы приложения.
    /// Если акцент "default" — ставит дефолтный под текущую тему.
    /// </summary>
    public static void ApplySavedAccentToResources(string effectiveThemeKey)
    {
        if (Application.Current == null) return;

        effectiveThemeKey = (effectiveThemeKey ?? "dark").ToLowerInvariant();
        if (effectiveThemeKey != "light" && effectiveThemeKey != "dark")
            effectiveThemeKey = "dark";

        // дефолтные цвета (как было у тебя в ThemeService)
        var defaultAccent = effectiveThemeKey == "light" ? "#512BD4" : "#7A5CFF";
        var accent = GetSavedAccentHexOrNull() ?? defaultAccent;

        SetColor("AccentColor", accent);
        // в проекте реально используется FabBackgroundColor — пусть акцент меняет его
        SetColor("FabBackgroundColor", accent);
    }

    private static void SetColor(string key, string hex)
    {
        if (Application.Current == null) return;

        var color = Color.FromArgb(hex);

        if (Application.Current.Resources.ContainsKey(key))
            Application.Current.Resources[key] = color;
        else
            Application.Current.Resources.Add(key, color);
    }
}
