using Microsoft.Extensions.DependencyInjection;

namespace EREAD;

/// <summary>
/// Маленький Service Locator на случай, когда MAUI создаёт страницы через XAML/Activator,
/// а не через DI (ShellContent DataTemplate / RegisterRoute).
/// </summary>
public static class ServiceHelper
{
    public static T GetRequiredService<T>() where T : notnull
    {
        var services = Application.Current?.Handler?.MauiContext?.Services;
        if (services == null)
            throw new InvalidOperationException("DI контейнер недоступен: Application.Current.Handler.MauiContext.Services == null");

        return services.GetRequiredService<T>();
    }

    public static T? GetService<T>() where T : class
    {
        var services = Application.Current?.Handler?.MauiContext?.Services;
        return services?.GetService<T>();
    }
}
