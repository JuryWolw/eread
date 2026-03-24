using System.Diagnostics;

namespace EREAD.Services
{
    /// <summary>
    /// Копирует шрифты из AppPackage (Resources/Fonts как MauiAsset с LogicalName "Fonts/...") в
    /// FileSystem.AppDataDirectory/fonts, чтобы их можно было использовать внутри WebView через base64 data-uri.
    /// </summary>
    public class FontInstallService
    {
        public string FontsDir { get; }

        public FontInstallService()
        {
            FontsDir = Path.Combine(FileSystem.AppDataDirectory, "fonts");
            Directory.CreateDirectory(FontsDir);
        }

        public string GetInstalledFontPath(string fileName)
        {
            if (string.IsNullOrWhiteSpace(fileName))
                return "";

            return Path.Combine(FontsDir, fileName);
        }

        public string GetInstalledFontFileUri(string fileName)
        {
            var path = GetInstalledFontPath(fileName);
            if (string.IsNullOrWhiteSpace(path))
                return "";

            return new Uri(path).AbsoluteUri; // file:///...
        }

        public async Task EnsureInstalledAsync(IEnumerable<string> fontFiles)
        {
            if (fontFiles == null) return;

            foreach (var file in fontFiles)
            {
                if (string.IsNullOrWhiteSpace(file))
                    continue;

                var destPath = Path.Combine(FontsDir, file);

                // Если файл есть и ненулевой — ок
                if (File.Exists(destPath))
                {
                    try
                    {
                        var len = new FileInfo(destPath).Length;
                        if (len > 0) continue;
                    }
                    catch
                    {
                        // если не удалось прочитать — попробуем переустановить
                    }
                }

                // Важно: в MAUI assets обычно доступны по LogicalName "Fonts/<file>"
                // но на практике встречаются разные варианты, поэтому пробуем несколько.
                var tryPaths = new[]
                {
                    $"Fonts/{file}",
                    $"Fonts\\{file}",

                    // fallback если кто-то менял LogicalName/структуру
                    $"Resources/Fonts/{file}",
                    $"Resources\\Fonts\\{file}",

                    // иногда попадается просто имя
                    file
                };

                Stream? src = null;

                foreach (var p in tryPaths)
                {
                    try
                    {
                        src = await FileSystem.OpenAppPackageFileAsync(p);
                        if (src != null)
                        {
                            Debug.WriteLine($"[FontInstallService] Opened from AppPackage: {p}");
                            break;
                        }
                    }
                    catch (Exception ex)
                    {
                        Debug.WriteLine($"[FontInstallService] Not found: {p} | {ex.GetType().Name}: {ex.Message}");
                    }
                }

                if (src == null)
                {
                    Debug.WriteLine($"[FontInstallService] SKIP: Font not found in AppPackage: {file}");
                    continue;
                }

                try
                {
                    Directory.CreateDirectory(FontsDir);

                    await using (src)
                    {
                        // Перезаписываем всегда, чтобы не держать битые/нулевые файлы
                        await using var dst = File.Create(destPath);
                        await src.CopyToAsync(dst);
                    }

                    // sanity-check: если вдруг записалось 0 байт — лог
                    try
                    {
                        var len = new FileInfo(destPath).Length;
                        if (len <= 0)
                            Debug.WriteLine($"[FontInstallService] WARNING: installed file is empty: {destPath}");
                    }
                    catch { }

                    Debug.WriteLine($"[FontInstallService] Installed: {destPath}");
                }
                catch (Exception ex)
                {
                    Debug.WriteLine($"[FontInstallService] FAILED copy: {file} | {ex.GetType().Name}: {ex.Message}");
                }
            }
        }
    }
}
