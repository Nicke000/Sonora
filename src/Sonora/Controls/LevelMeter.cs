using System.Windows;
using System.Windows.Media;
using Sonora.Services;

namespace Sonora.Controls;

public sealed class LevelMeter : FrameworkElement
{
    public static readonly DependencyProperty LevelProperty = DependencyProperty.Register(
        nameof(Level), typeof(double), typeof(LevelMeter),
        new PropertyMetadata(0.0, (d, _) => ((LevelMeter)d).InvalidateVisual()));

    public static readonly DependencyProperty IsActiveProperty = DependencyProperty.Register(
        nameof(IsActive), typeof(bool), typeof(LevelMeter),
        new PropertyMetadata(true, (d, _) => ((LevelMeter)d).InvalidateVisual()));

    private Brush? _trackBrush;
    private Brush? _fillBrush;
    private Brush? _glowBrush;

    public LevelMeter()
    {
        ThemeService.ThemeChanged += OnThemeChanged;
        UpdateThemeBrushes();
    }

    public double Level
    {
        get => (double)GetValue(LevelProperty);
        set => SetValue(LevelProperty, value);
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
        _trackBrush = new SolidColorBrush(ThemeService.GetColor("TrackBrush", Color.FromRgb(0x1A, 0x27, 0x40)));
        _trackBrush.Freeze();

        var gradient = new LinearGradientBrush { StartPoint = new Point(0, 0), EndPoint = new Point(1, 0) };
        gradient.GradientStops.Add(new GradientStop(Color.FromRgb(0x22, 0xD3, 0xEE), 0));
        gradient.GradientStops.Add(new GradientStop(Color.FromRgb(0x34, 0xD3, 0x99), 0.5));
        gradient.GradientStops.Add(new GradientStop(Color.FromRgb(0xFB, 0xBF, 0x24), 0.78));
        gradient.GradientStops.Add(new GradientStop(Color.FromRgb(0xF8, 0x71, 0x71), 1));
        gradient.Freeze();
        _fillBrush = gradient;

        _glowBrush = new SolidColorBrush(Color.FromArgb(70, 255, 255, 255));
        _glowBrush.Freeze();
    }

    protected override void OnRender(DrawingContext dc)
    {
        var width = ActualWidth;
        var height = ActualHeight;
        if (width < 8 || height < 3) return;

        var radius = height / 2;
        if (_trackBrush == null || _fillBrush == null) return;
        dc.DrawRoundedRectangle(_trackBrush, null, new Rect(0, 0, width, height), radius, radius);

        var level = Math.Clamp(Level, 0, 1);
        if (level <= 0.001) return;

        var fillWidth = Math.Max(height, width * level);
        dc.PushClip(new RectangleGeometry(new Rect(0, 0, fillWidth, height), radius, radius));
        dc.DrawRectangle(_fillBrush, null, new Rect(0, 0, width, height));
        dc.Pop();

        if (level > 0.03 && _glowBrush != null)
            dc.DrawRoundedRectangle(_glowBrush, null, new Rect(0, 0, Math.Min(fillWidth, width), 1.2), 1, 1);
    }
}
