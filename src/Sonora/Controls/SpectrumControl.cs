using System.Windows;
using System.Windows.Media;
using Sonora.Services;

namespace Sonora.Controls;

public sealed class SpectrumControl : FrameworkElement
{
    public static readonly DependencyProperty ValuesProperty = DependencyProperty.Register(
        nameof(Values), typeof(float[]), typeof(SpectrumControl),
        new PropertyMetadata(null, (d, _) => ((SpectrumControl)d).InvalidateVisual()));

    public static readonly DependencyProperty IsActiveProperty = DependencyProperty.Register(
        nameof(IsActive), typeof(bool), typeof(SpectrumControl),
        new PropertyMetadata(true, (d, _) => ((SpectrumControl)d).InvalidateVisual()));

    private Brush? _barBrush;
    private Pen? _basePen;

    public SpectrumControl()
    {
        ThemeService.ThemeChanged += OnThemeChanged;
        UpdateThemeBrushes();
    }

    public float[]? Values
    {
        get => (float[]?)GetValue(ValuesProperty);
        set => SetValue(ValuesProperty, value);
    }

    public bool IsActive
    {
        get => (bool)GetValue(IsActiveProperty);
        set => SetValue(IsActiveProperty, value);
    }

    private void OnThemeChanged()
    {
        Dispatcher.Invoke(() =>
        {
            UpdateThemeBrushes();
            InvalidateVisual();
        });
    }

    private void UpdateThemeBrushes()
    {
        var light = ThemeService.IsLight;
        var accent = ThemeService.GetColor("AccentColor", Color.FromRgb(0x22, 0xD3, 0xEE));
        var brush = new LinearGradientBrush { StartPoint = new Point(0, 1), EndPoint = new Point(0, 0) };
        brush.GradientStops.Add(new GradientStop(Color.FromArgb(210, 14, 116, 144), 0));
        brush.GradientStops.Add(new GradientStop(Color.FromArgb(235, accent.R, accent.G, accent.B), 0.45));
        brush.GradientStops.Add(new GradientStop(Color.FromArgb(235, 139, 92, 246), 0.8));
        brush.GradientStops.Add(new GradientStop(Color.FromArgb(235, 244, 114, 182), 1));
        brush.Freeze();
        _barBrush = brush;

        var basePen = new Pen(new SolidColorBrush(light ? Color.FromArgb(30, 0, 0, 0) : Color.FromArgb(40, 255, 255, 255)), 1);
        basePen.Freeze();
        _basePen = basePen;
    }

    protected override void OnRender(DrawingContext dc)
    {
        var width = ActualWidth;
        var height = ActualHeight;
        if (width < 20 || height < 20) return;

        var values = Values;
        var count = values?.Length ?? 0;
        if (count == 0) return;

        var gap = 3.0;
        var barWidth = Math.Max(2.0, (width - gap * (count - 1)) / count);
        var dim = IsActive ? 1.0 : 0.4;
        var brush = _barBrush;
        if (brush == null) return;

        dc.PushOpacity(dim);
        for (var i = 0; i < count; i++)
        {
            var level = Math.Clamp(values![i], 0, 1);
            var h = Math.Max(2, level * height);
            var x = i * (barWidth + gap);
            var rect = new Rect(x, height - h, barWidth, h);
            var radius = Math.Min(barWidth / 2, 3);
            dc.DrawRoundedRectangle(brush, null, rect, radius, radius);
        }

        if (_basePen != null)
            dc.DrawLine(_basePen, new Point(0, height - 0.5), new Point(width, height - 0.5));
        dc.Pop();
    }
}
