using Microsoft.Maui.Graphics;
using Microsoft.Maui.Controls;
using EREAD.Helpers;

namespace EREAD.Controls;

public class ChartBar
{
    public string Label { get; set; } = "";
    public double Value { get; set; } // minutes
}

public sealed class BarChartView : GraphicsView
{
    public static readonly BindableProperty ItemsProperty =
        BindableProperty.Create(nameof(Items), typeof(IList<ChartBar>), typeof(BarChartView),
            defaultValue: null, propertyChanged: (b, o, n) => ((BarChartView)b).Invalidate());

    public static readonly BindableProperty SubtitleProperty =
        BindableProperty.Create(nameof(Subtitle), typeof(string), typeof(BarChartView),
            defaultValue: "", propertyChanged: (b, o, n) => ((BarChartView)b).Invalidate());

    public IList<ChartBar>? Items
    {
        get => (IList<ChartBar>?)GetValue(ItemsProperty);
        set => SetValue(ItemsProperty, value);
    }

    public string Subtitle
    {
        get => (string)GetValue(SubtitleProperty);
        set => SetValue(SubtitleProperty, value);
    }

    public BarChartView()
    {
        Drawable = new BarChartDrawable(this);
    }

    private sealed class BarChartDrawable : IDrawable
    {
        private readonly BarChartView _view;

        public BarChartDrawable(BarChartView view) => _view = view;

        private static Color GetResColor(string key, string fallbackHex)
        {
            try
            {
                if (Application.Current?.Resources != null &&
                    Application.Current.Resources.TryGetValue(key, out var val) &&
                    val is Color c)
                    return c;
            }
            catch { /* ignore */ }

            return Color.FromArgb(fallbackHex);
        }

        public void Draw(ICanvas canvas, RectF dirtyRect)
        {
            var items = _view.Items;
            canvas.SaveState();

            canvas.FillColor = Colors.Transparent;
            canvas.FillRectangle(dirtyRect);

            // theme-aware colors
            var textSecondary = GetResColor("SecondaryTextColor", ThemeService.IsDark() ? "#9A9A9A" : "#666666");
            var border = GetResColor("CardBorderColor", ThemeService.IsDark() ? "#2A2A2A" : "#E5E5E5");
            var accent = GetResColor("AccentColor", ThemeService.IsDark() ? "#7A5CFF" : "#512BD4");

            if (items == null || items.Count == 0)
            {
                canvas.FontSize = 12;
                canvas.FontColor = textSecondary;
                canvas.DrawString("Нет данных за выбранный период",
                    dirtyRect, HorizontalAlignment.Center, VerticalAlignment.Center);
                canvas.RestoreState();
                return;
            }

            var w = dirtyRect.Width;
            var h = dirtyRect.Height;

            var padding = 10f;
            var bottom = 20f;
            var top = 8f;

            var plot = new RectF(dirtyRect.X + padding, dirtyRect.Y + top, w - 2 * padding, h - top - bottom);

            var max = items.Max(x => x.Value);
            if (max <= 0.01) max = 1;

            int n = items.Count;
            var gap = 6f;
            var barW = Math.Max(3f, (plot.Width - gap * (n - 1)) / n);

            // subtle grid line at 50%
            canvas.StrokeColor = border.WithAlpha(0.55f);
            canvas.StrokeSize = 1;
            var y50 = plot.Y + plot.Height * 0.5f;
            canvas.DrawLine(plot.X, y50, plot.X + plot.Width, y50);

            for (int i = 0; i < n; i++)
            {
                var v = items[i].Value;
                var bh = (float)(plot.Height * (v / max));
                var x = plot.X + i * (barW + gap);
                var y = plot.Y + plot.Height - bh;

                canvas.FillColor = accent;
                canvas.FillRoundedRectangle(x, y, barW, bh, 6);

                var label = items[i].Label ?? "";
                canvas.FontSize = 10;
                canvas.FontColor = textSecondary;
                canvas.DrawString(label,
                    new RectF(x - 8, plot.Y + plot.Height + 2, barW + 16, 16),
                    HorizontalAlignment.Center, VerticalAlignment.Top);
            }

            canvas.RestoreState();
        }
    }
}
