using Microsoft.Maui.ApplicationModel;
using Microsoft.Maui.Controls;

namespace EREAD.Helpers;

public static class ThemeService
{
    private const string ThemePrefKey = "app_theme"; // "dark" | "light" | "system"

    public static void ApplySavedTheme()
    {
        var saved = Preferences.Default.Get(ThemePrefKey, "dark");
        ApplyTheme(saved);
    }

    public static string GetSavedThemeRaw()
        => Preferences.Default.Get(ThemePrefKey, "dark");

    public static bool IsSystem()
        => string.Equals(GetSavedThemeRaw(), "system", StringComparison.OrdinalIgnoreCase);

    public static bool IsDark()
        => string.Equals(GetEffectiveThemeKey(), "dark", StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// Возвращает реальную тему, которую нужно применить к ресурсам (dark/light),
    /// даже если пользователь выбрал system.
    /// </summary>
    public static string GetEffectiveThemeKey()
    {
        if (Application.Current == null) return "dark";

        var saved = (GetSavedThemeRaw() ?? "dark").ToLowerInvariant();
        if (saved == "light") return "light";
        if (saved == "dark") return "dark";

        // system
        return Application.Current.RequestedTheme == AppTheme.Light ? "light" : "dark";
    }

    public static void ApplyTheme(string theme)
    {
        if (Application.Current == null) return;

        theme = (theme ?? "dark").ToLowerInvariant();
        if (theme != "light" && theme != "dark" && theme != "system")
            theme = "dark";

        Preferences.Default.Set(ThemePrefKey, theme);

        // AppTheme для системы: если system — Unspecified
        Application.Current.UserAppTheme = theme switch
        {
            "light" => AppTheme.Light,
            "dark" => AppTheme.Dark,
            _ => AppTheme.Unspecified
        };

        // Ресурсы красим по "эффективной" теме
        var effective = GetEffectiveThemeKey();

        if (effective == "light")
        {
            SetColor("PageBackgroundColor", "#FFFFFF");
            SetColor("SurfaceColor", "#F3F3F3");

            SetColor("CardBackgroundColor", "#FFFFFF");
            SetColor("CardBorderColor", "#E5E5E5");

            SetColor("PrimaryTextColor", "#111111");
            SetColor("SecondaryTextColor", "#666666");

            // базовый — дальше AccentColorService может переопределить
            SetColor("FabBackgroundColor", "#512BD4");
            SetColor("FabForegroundColor", "#FFFFFF");

            SetColor("DangerColor", "#B00020");

            // Reader chrome/overlay (light)
            SetColor("ReaderChromeBackgroundColor", "#E6FFFFFF");
            SetColor("ReaderChromeButtonBackgroundColor", "#CCFFFFFF");
            SetColor("ReaderChromeButtonForegroundColor", "#111111");
            SetColor("ReaderChromeSecondaryTextColor", "#B3666666");

            SetColor("ReaderOverlayBackgroundColor", "#E6FFFFFF");
            SetColor("ReaderOverlayStrokeColor", "#80E5E5E5");
            SetColor("ReaderOverlayItemBackgroundColor", "#B3F3F3F3");
            SetColor("ReaderOverlayItemTextColor", "#111111");
            SetColor("ReaderOverlayHandleColor", "#99666666");
        }
        else
        {
            SetColor("PageBackgroundColor", "#121212");
            SetColor("SurfaceColor", "#171717");

            SetColor("CardBackgroundColor", "#1E1E1E");
            SetColor("CardBorderColor", "#2A2A2A");

            SetColor("PrimaryTextColor", "#EDEDED");
            SetColor("SecondaryTextColor", "#9A9A9A");

            // базовый — дальше AccentColorService может переопределить
            SetColor("FabBackgroundColor", "#7A5CFF");
            SetColor("FabForegroundColor", "#FFFFFF");

            SetColor("DangerColor", "#8B0000");

            // Reader chrome/overlay (dark)
            SetColor("ReaderChromeBackgroundColor", "#E6121212");
            SetColor("ReaderChromeButtonBackgroundColor", "#CC1E1E1E");
            SetColor("ReaderChromeButtonForegroundColor", "#FFFFFF");
            SetColor("ReaderChromeSecondaryTextColor", "#B39A9A9A");

            SetColor("ReaderOverlayBackgroundColor", "#E01A1A1A");
            SetColor("ReaderOverlayStrokeColor", "#802A2A2A");
            SetColor("ReaderOverlayItemBackgroundColor", "#B3141414");
            SetColor("ReaderOverlayItemTextColor", "#EDEDED");
            SetColor("ReaderOverlayHandleColor", "#996A6A6A");
        }

        // ✅ применяем сохранённый акцент поверх темы
        AccentColorService.ApplySavedAccentToResources(effective);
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
