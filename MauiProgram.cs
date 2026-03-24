using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

#if ANDROID
using Android.Webkit;
using Microsoft.Maui.Handlers;
#endif

using EREAD.Services;
using EREAD.ViewModels;
using EREAD.Views;

namespace EREAD
{
    public static class MauiProgram
    {
        public static MauiApp CreateMauiApp()
        {
                  
            
            
            var builder = MauiApp.CreateBuilder();
            builder
                .UseMauiApp<App>()
                .ConfigureFonts(fonts =>
                {
                    // --------------------
                    // Inter (OTF)
                    // --------------------
                    fonts.AddFont("Inter-Regular.otf", "InterRegular");
                    fonts.AddFont("Inter-SemiBold.otf", "InterSemiBold");
                    fonts.AddFont("Inter-Black.otf", "InterBlack");

                    // --------------------
                    // Lora
                    // --------------------
                    fonts.AddFont("Lora.ttf", "LoraRegular");

                    // --------------------
                    // Merriweather
                    // --------------------
                    fonts.AddFont("Merriweather-Regular.ttf", "MerriweatherRegular");
                    fonts.AddFont("Merriweather-Bold.ttf", "MerriweatherBold");
                    fonts.AddFont("Merriweather-Black.ttf", "MerriweatherBlack");

                    // --------------------
                    // Montserrat
                    // --------------------
                    fonts.AddFont("Montserrat-Regular.ttf", "MontserratRegular");
                    fonts.AddFont("Montserrat-Medium.ttf", "MontserratMedium");
                    fonts.AddFont("Montserrat-Bold.ttf", "MontserratBold");
                    fonts.AddFont("Montserrat-Black.ttf", "MontserratBlack");

                    // --------------------
                    // Noto Serif
                    // --------------------
                    fonts.AddFont("NotoSerif-Regular.ttf", "NotoSerifRegular");
                    fonts.AddFont("NotoSerif-Bold.ttf", "NotoSerifBold");

                    // --------------------
                    // Open Sans
                    // (ВАЖНО: у тебя файл OpenSans-Semibold.ttf, а не SemiBold)
                    // --------------------
                    fonts.AddFont("OpenSans-Regular.ttf", "OpenSansRegular");
                    fonts.AddFont("OpenSans-Semibold.ttf", "OpenSansSemibold");

                    // --------------------
                    // PT Serif (Web)
                    // --------------------
                    fonts.AddFont("PT_Serif-Web-Regular.ttf", "PTSerifRegular");
                    fonts.AddFont("PT_Serif-Web-Bold.ttf", "PTSerifBold");

                    // --------------------
                    // Roboto
                    // --------------------
                    fonts.AddFont("Roboto.ttf", "RobotoRegular");

                    // --------------------
                    // Source Serif 4
                    // --------------------
                    fonts.AddFont("SourceSerif4-Regular.ttf", "SourceSerif4Regular");
                    fonts.AddFont("SourceSerif4-Bold.ttf", "SourceSerif4Bold");
                    fonts.AddFont("SourceSerif4-Black.ttf", "SourceSerif4Black");
                });

#if ANDROID
            WebViewHandler.Mapper.AppendToMapping("EREAD_WebView_FileAccess", (handler, view) =>
            {
                var settings = handler.PlatformView.Settings;

                settings.JavaScriptEnabled = true;

                settings.AllowFileAccess = true;
                settings.AllowContentAccess = true;
                settings.AllowFileAccessFromFileURLs = true;
                settings.AllowUniversalAccessFromFileURLs = true;

                settings.MixedContentMode = MixedContentHandling.AlwaysAllow;
            });
#endif

            // --------------------
            // Services
            // --------------------
            builder.Services.AddSingleton<ReadingStatsService>();
            builder.Services.AddSingleton<LibraryStorageService>();
            builder.Services.AddSingleton<EpubImportService>();
            builder.Services.AddSingleton<IProgressSaveDebouncer, ProgressSaveDebouncer>();
            builder.Services.AddSingleton<FontInstallService>();

            // --------------------
            // ViewModels
            // --------------------
            builder.Services.AddTransient<StatsViewModel>();
            builder.Services.AddTransient<LibraryViewModel>();
            builder.Services.AddTransient<ReaderViewModel>();
            builder.Services.AddTransient<SettingsViewModel>();

            // --------------------
            // Pages
            // --------------------
            builder.Services.AddTransient<MainPage>();     // <-- НОВОЕ: главный экран 3-оконного UI

            builder.Services.AddTransient<StatsPage>();
            builder.Services.AddTransient<LibraryPage>();
            builder.Services.AddTransient<ReaderPage>();
            builder.Services.AddTransient<SettingsPage>();

            // Если реально есть и используется:
            builder.Services.AddTransient<AccentPickerPage>();

#if DEBUG
            builder.Logging.AddDebug();
#endif

            return builder.Build();
        }
    
    
    
    
    
    
    }
}
