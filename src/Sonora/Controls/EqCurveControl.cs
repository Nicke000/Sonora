using System.Collections.ObjectModel;
using System.Collections.Specialized;
using System.ComponentModel;
using System.Globalization;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using Sonora.Models;
using Sonora.Services;
using Sonora.ViewModels;

namespace Sonora.Controls;

public sealed class EqCurveControl : FrameworkElement
{
    public static readonly DependencyProperty BandsProperty = DependencyProperty.Register(
        nameof(Bands), typeof(ObservableCollection<BandViewModel>), typeof(EqCurveControl),
        new PropertyMetadata(null, OnBandsChanged));

    public static readonly DependencyProperty IsActiveProperty = DependencyProperty.Register(
        nameof(IsActive), typeof(bool), typeof(EqCurveControl),
        new PropertyMetadata(true, (d, _) => ((EqCurveControl)d).InvalidateVisual()));

    private readonly DispatcherTimer _animTimer;
    private readonly double[] _displayGains = new double[10];
    private readonly double[] _targetGains = new double[10];
    private readonly BiquadCoefficients[] _coeffs = new BiquadCoefficients[10];
    private bool _initialized;
    private int _dragIndex = -1;
    private int _hoverIndex = -1;
    private StreamGeometry? _curve;
    private StreamGeometry? _fill;
    private readonly Typeface _typeface = new(new FontFamily("Segoe UI"), FontStyles.Normal, FontWeights.Normal, FontStretches.Normal);
    private readonly Typeface _typefaceBold = new(new FontFamily("Segoe UI"), FontStyles.Normal, FontWeights.Bold, FontStretches.Normal);

    private double[] _freqs = Array.Empty<double>();
    private double[] _cos1 = Array.Empty<double>();
    private double[] _sin1 = Array.Empty<double>();
    private double[] _cos2 = Array.Empty<double>();
    private double[] _sin2 = Array.Empty<double>();
    private int _cachePoints;
    private int _cacheStep;

    private Pen _gridPen = new(Brushes.Transparent, 1);
    private Pen _zeroPen = new(Brushes.Transparent, 1);
    private Pen _curveGlow1 = new(Brushes.Transparent, 10);
    private Pen _curveGlow2 = new(Brushes.Transparent, 5);
    private Pen _curveMain = new(Brushes.Transparent, 2.4);
    private Pen _ringPen = new(Brushes.Transparent, 1.8);
    private Pen _ringPenHover = new(Brushes.Transparent, 2.4);
    private Pen _dashPen = new(Brushes.Transparent, 1);
    private Pen _tooltipBorder = new(Brushes.Transparent, 1);
    private Brush _labelBrush = Brushes.Gray;
    private Brush _valueBrush = Brushes.Gray;
    private Brush _handleFill = Brushes.Black;
    private Brush _innerDot = Brushes.White;
    private Brush _tooltipBg = Brushes.Black;
    private Brush _fillBrush = Brushes.Transparent;
    private Color _accent = Color.FromRgb(0x22, 0xD3, 0xEE);

    public EqCurveControl()
    {
        ClipToBounds = true;
        Focusable = true;
        _animTimer = new DispatcherTimer(DispatcherPriority.Render) { Interval = TimeSpan.FromMilliseconds(16) };
        _animTimer.Tick += (_, _) => AnimateTick();
        SizeChanged += (_, _) => { Rebuild(); };
        Loaded += (_, _) => { UpdateThemeBrushes(); Rebuild(); };
        ThemeService.ThemeChanged += OnThemeChanged;
        UpdateThemeBrushes();
    }

    public ObservableCollection<BandViewModel>? Bands
    {
        get => (ObservableCollection<BandViewModel>?)GetValue(BandsProperty);
        set => SetValue(BandsProperty, value);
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
            Rebuild();
            InvalidateVisual();
        });
    }

    private void UpdateThemeBrushes()
    {
        var light = ThemeService.IsLight;
        _accent = ThemeService.GetColor("AccentColor", Color.FromRgb(0x22, 0xD3, 0xEE));
        var text2 = ThemeService.GetColor("Text2Color", Color.FromRgb(0xB6, 0xC4, 0xDB));
        var text3 = ThemeService.GetColor("Text3Color", Color.FromRgb(0x8B, 0x9B, 0xB8));
        var card = ThemeService.GetColor("CardColor", Color.FromRgb(0x11, 0x1A, 0x2B));
        var text = ThemeService.GetColor("TextColor", Color.FromRgb(0xF2, 0xF7, 0xFF));

        var gridColor = light ? Color.FromArgb(22, 0, 0, 0) : Color.FromArgb(22, 255, 255, 255);
        var zeroColor = light ? Color.FromArgb(48, 0, 0, 0) : Color.FromArgb(52, 255, 255, 255);
        _gridPen = new Pen(new SolidColorBrush(gridColor), 1);
        _zeroPen = new Pen(new SolidColorBrush(zeroColor), 1);
        _gridPen.Freeze();
        _zeroPen.Freeze();

        _labelBrush = new SolidColorBrush(text3);
        _valueBrush = new SolidColorBrush(text2);
        _handleFill = new SolidColorBrush(light ? Colors.White : Color.FromRgb(10, 18, 30));
        _innerDot = new SolidColorBrush(light ? Color.FromRgb(20, 32, 51) : Color.FromRgb(244, 251, 255));
        _tooltipBg = new SolidColorBrush(light ? Color.FromArgb(246, 255, 255, 255) : Color.FromArgb(238, 15, 24, 39));
        _tooltipBorder = new Pen(new SolidColorBrush(Color.FromArgb(140, _accent.R, _accent.G, _accent.B)), 1);
        _labelBrush.Freeze(); _valueBrush.Freeze(); _handleFill.Freeze(); _innerDot.Freeze();
        _tooltipBg.Freeze(); _tooltipBorder.Freeze();

        _curveGlow1 = new Pen(new SolidColorBrush(Color.FromArgb(18, _accent.R, _accent.G, _accent.B)), 10);
        _curveGlow2 = new Pen(new SolidColorBrush(Color.FromArgb(42, _accent.R, _accent.G, _accent.B)), 5);
        _curveMain = new Pen(new SolidColorBrush(_accent), 2.4);
        _curveGlow1.Freeze(); _curveGlow2.Freeze(); _curveMain.Freeze();

        _ringPen = new Pen(new SolidColorBrush(_accent), 1.8);
        _ringPenHover = new Pen(new SolidColorBrush(_accent), 2.4);
        _ringPen.Freeze(); _ringPenHover.Freeze();

        _dashPen = new Pen(new SolidColorBrush(Color.FromArgb(60, _accent.R, _accent.G, _accent.B)), 1)
        {
            DashStyle = new DashStyle(new double[] { 2, 3 }, 0)
        };
        _dashPen.Freeze();

        _fillBrush = new LinearGradientBrush(
            Color.FromArgb(light ? (byte)55 : (byte)70, _accent.R, _accent.G, _accent.B),
            Color.FromArgb(0, _accent.R, _accent.G, _accent.B), 90);
        _fillBrush.Freeze();

        _ = card;
        _ = text;
    }

    private static void OnBandsChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        var control = (EqCurveControl)d;
        if (e.OldValue is ObservableCollection<BandViewModel> old)
        {
            old.CollectionChanged -= control.OnCollectionChanged;
            foreach (var b in old) b.PropertyChanged -= control.OnBandPropertyChanged;
        }
        if (e.NewValue is ObservableCollection<BandViewModel> collection)
        {
            collection.CollectionChanged += control.OnCollectionChanged;
            foreach (var b in collection) b.PropertyChanged += control.OnBandPropertyChanged;
            control.SyncTargets(immediate: true);
        }
        control.Rebuild();
    }

    private void OnCollectionChanged(object? sender, NotifyCollectionChangedEventArgs e)
    {
        if (e.OldItems != null)
            foreach (BandViewModel b in e.OldItems) b.PropertyChanged -= OnBandPropertyChanged;
        if (e.NewItems != null)
            foreach (BandViewModel b in e.NewItems) b.PropertyChanged += OnBandPropertyChanged;
        SyncTargets(immediate: false);
        Rebuild();
    }

    private void OnBandPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName != nameof(BandViewModel.Gain)) return;
        SyncTargets(immediate: false);
        if (!_animTimer.IsEnabled) _animTimer.Start();
    }

    private void SyncTargets(bool immediate)
    {
        if (Bands == null) return;
        for (var i = 0; i < _targetGains.Length; i++)
            _targetGains[i] = i < Bands.Count ? Bands[i].Gain : 0;

        if (immediate || !_initialized)
        {
            Array.Copy(_targetGains, _displayGains, _targetGains.Length);
            _initialized = true;
            Rebuild();
        }
        else
        {
            _animTimer.Start();
        }
    }

    private void AnimateTick()
    {
        var moving = false;
        for (var i = 0; i < _displayGains.Length; i++)
        {
            var diff = _targetGains[i] - _displayGains[i];
            if (Math.Abs(diff) > 0.01)
            {
                _displayGains[i] += diff * 0.3;
                moving = true;
            }
            else
            {
                _displayGains[i] = _targetGains[i];
            }
        }
        Rebuild();
        if (!moving) _animTimer.Stop();
    }

    private void EnsureFrequencyCache(double plotW, int step)
    {
        var points = (int)(plotW / step) + 1;
        if (points == _cachePoints && step == _cacheStep) return;
        _cachePoints = points;
        _cacheStep = step;
        _freqs = new double[points];
        _cos1 = new double[points];
        _sin1 = new double[points];
        _cos2 = new double[points];
        _sin2 = new double[points];
        const double sampleRate = 48000.0;
        for (var i = 0; i < points; i++)
        {
            var freq = 20 * Math.Pow(1000, (i * (double)step) / plotW);
            _freqs[i] = freq;
            var w = 2 * Math.PI * freq / sampleRate;
            _cos1[i] = Math.Cos(w);
            _sin1[i] = Math.Sin(w);
            _cos2[i] = Math.Cos(2 * w);
            _sin2[i] = Math.Sin(2 * w);
        }
    }

    private void Rebuild()
    {
        var width = ActualWidth;
        var height = ActualHeight;
        if (width < 40 || height < 40)
        {
            _curve = null;
            _fill = null;
            InvalidateVisual();
            return;
        }

        var left = 34.0;
        var right = 14.0;
        var top = 14.0;
        var bottom = 24.0;
        var plotW = Math.Max(10, width - left - right);
        var plotH = Math.Max(10, height - top - bottom);
        const double sampleRate = 48000.0;
        var step = plotW > 1100 ? 4 : plotW > 700 ? 3 : 2;
        EnsureFrequencyCache(plotW, step);

        for (var i = 0; i < 10; i++)
            _coeffs[i] = BiquadCoefficients.Create(EqBandDefinition.All[i].Frequency, EqBandDefinition.All[i].Q, _displayGains[i], sampleRate);

        var curve = new StreamGeometry();
        var fill = new StreamGeometry();
        using (var ctx = curve.Open())
        using (var fctx = fill.Open())
        {
            var first = true;
            fctx.BeginFigure(new Point(left, top + plotH), true, true);
            for (var i = 0; i < _cachePoints; i++)
            {
                var db = 0.0;
                for (var b = 0; b < 10; b++)
                    db += _coeffs[b].MagnitudeDb(_cos1[i], _sin1[i], _cos2[i], _sin2[i]);
                var y = top + (12 - Math.Clamp(db, -12, 12)) / 24.0 * plotH;
                var point = new Point(left + i * step, y);
                if (first)
                {
                    ctx.BeginFigure(point, false, false);
                    fctx.LineTo(point, true, false);
                    first = false;
                }
                else
                {
                    ctx.LineTo(point, true, false);
                    fctx.LineTo(point, true, false);
                }
            }
            fctx.LineTo(new Point(left + plotW, top + plotH), true, false);
            fctx.LineTo(new Point(left, top + plotH), true, false);
        }
        curve.Freeze();
        fill.Freeze();
        _curve = curve;
        _fill = fill;
        InvalidateVisual();
    }

    protected override void OnRender(DrawingContext dc)
    {
        var width = ActualWidth;
        var height = ActualHeight;
        if (width < 40 || height < 40) return;

        var left = 34.0;
        var right = 14.0;
        var top = 14.0;
        var bottom = 24.0;
        var plotW = Math.Max(10, width - left - right);
        var plotH = Math.Max(10, height - top - bottom);
        var dim = IsActive ? 1.0 : 0.45;

        dc.PushOpacity(dim);

        for (var db = -12; db <= 12; db += 6)
        {
            var y = top + (12 - db) / 24.0 * plotH;
            dc.DrawLine(db == 0 ? _zeroPen : _gridPen, new Point(left, y), new Point(left + plotW, y));
            var text = MakeText(db > 0 ? $"+{db}" : db.ToString(), 10.5, _labelBrush);
            dc.DrawText(text, new Point(4, y - text.Height / 2));
        }

        for (var i = 0; i < EqBandDefinition.All.Length; i++)
        {
            var x = left + Math.Log10(EqBandDefinition.All[i].Frequency / 20.0) / 3.0 * plotW;
            dc.DrawLine(_gridPen, new Point(x, top), new Point(x, top + plotH));
            if (i % 2 == 0 || plotW > 520)
            {
                var text = MakeText(EqBandDefinition.All[i].Label, 10.5, _labelBrush);
                var tx = Math.Clamp(x - text.Width / 2, left, left + plotW - text.Width);
                dc.DrawText(text, new Point(tx, top + plotH + 6));
            }
        }

        if (_fill != null) dc.DrawGeometry(_fillBrush, null, _fill);
        if (_curve != null)
        {
            dc.DrawGeometry(null, _curveGlow1, _curve);
            dc.DrawGeometry(null, _curveGlow2, _curve);
            dc.DrawGeometry(null, _curveMain, _curve);
        }

        for (var i = 0; i < _displayGains.Length; i++)
        {
            var x = left + Math.Log10(EqBandDefinition.All[i].Frequency / 20.0) / 3.0 * plotW;
            var y = top + (12 - Math.Clamp(_displayGains[i], -12, 12)) / 24.0 * plotH;
            var zeroY = top + 12 / 24.0 * plotH;
            dc.DrawLine(_dashPen, new Point(x, zeroY), new Point(x, y));

            var isHover = i == _hoverIndex || i == _dragIndex;
            var radius = isHover ? 10.0 : 8.0;
            dc.DrawEllipse(_handleFill, isHover ? _ringPenHover : _ringPen, new Point(x, y), radius, radius);
            dc.DrawEllipse(_innerDot, null, new Point(x, y), isHover ? 3.2 : 2.6, isHover ? 3.2 : 2.6);
        }

        if (_dragIndex >= 0 || _hoverIndex >= 0)
        {
            var i = _dragIndex >= 0 ? _dragIndex : _hoverIndex;
            var x = left + Math.Log10(EqBandDefinition.All[i].Frequency / 20.0) / 3.0 * plotW;
            var y = top + (12 - Math.Clamp(_displayGains[i], -12, 12)) / 24.0 * plotH;
            var text = MakeText($"{EqBandDefinition.All[i].Label} Hz  {_displayGains[i]:+0.0;-0.0;0.0} dB", 11.5, _valueBrush, bold: true);
            var boxW = text.Width + 16;
            var boxH = text.Height + 8;
            var bx = Math.Clamp(x - boxW / 2, left, left + plotW - boxW);
            var by = Math.Clamp(y - boxH - 12, top, top + plotH - boxH);
            dc.DrawRoundedRectangle(_tooltipBg, _tooltipBorder, new Rect(bx, by, boxW, boxH), 7, 7);
            dc.DrawText(text, new Point(bx + 8, by + 4));
        }

        dc.Pop();
    }

    private FormattedText MakeText(string text, double size, Brush brush, bool bold = false)
    {
        return new FormattedText(text, CultureInfo.CurrentCulture, System.Windows.FlowDirection.LeftToRight,
            bold ? _typefaceBold : _typeface, size, brush, VisualTreeHelper.GetDpi(this).PixelsPerDip);
    }

    private double YToGain(double y)
    {
        var top = 14.0;
        var plotH = Math.Max(10, ActualHeight - 14 - 24);
        var t = Math.Clamp((y - top) / plotH, 0, 1);
        return Math.Round(12 - t * 24, 1);
    }

    private int HitTestBand(Point point)
    {
        if (Bands == null) return -1;
        var left = 34.0;
        var plotW = Math.Max(10, ActualWidth - left - 14);
        for (var i = 0; i < Bands.Count; i++)
        {
            var x = left + Math.Log10(EqBandDefinition.All[i].Frequency / 20.0) / 3.0 * plotW;
            if (Math.Abs(point.X - x) < 18) return i;
        }
        return -1;
    }

    protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e)
    {
        base.OnMouseLeftButtonDown(e);
        var point = e.GetPosition(this);
        var index = HitTestBand(point);
        if (index < 0) return;
        _dragIndex = index;
        _hoverIndex = index;
        CaptureMouse();
        UpdateBandFromPoint(index, point);
        e.Handled = true;
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        var point = e.GetPosition(this);
        if (_dragIndex >= 0)
        {
            UpdateBandFromPoint(_dragIndex, point);
            return;
        }
        var index = HitTestBand(point);
        if (index != _hoverIndex)
        {
            _hoverIndex = index;
            Cursor = index >= 0 ? Cursors.SizeNS : Cursors.Arrow;
            InvalidateVisual();
        }
    }

    protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e)
    {
        base.OnMouseLeftButtonUp(e);
        if (_dragIndex >= 0)
        {
            _dragIndex = -1;
            ReleaseMouseCapture();
            InvalidateVisual();
        }
    }

    protected override void OnMouseLeave(MouseEventArgs e)
    {
        base.OnMouseLeave(e);
        if (_dragIndex < 0)
        {
            _hoverIndex = -1;
            InvalidateVisual();
        }
    }

    protected override void OnMouseWheel(MouseWheelEventArgs e)
    {
        base.OnMouseWheel(e);
        var index = HitTestBand(e.GetPosition(this));
        if (index < 0 || Bands == null) return;
        var delta = e.Delta > 0 ? 0.5 : -0.5;
        Bands[index].Gain = Math.Round(Math.Clamp(Bands[index].Gain + delta, -12, 12), 1);
        e.Handled = true;
    }

    private void UpdateBandFromPoint(int index, Point point)
    {
        if (Bands == null || index >= Bands.Count) return;
        var gain = YToGain(point.Y);
        Bands[index].Gain = gain;
        _displayGains[index] = gain;
        Rebuild();
    }
}

internal readonly struct BiquadCoefficients
{
    private readonly double _b0, _b1, _b2, _a1, _a2;

    private BiquadCoefficients(double b0, double b1, double b2, double a1, double a2)
    {
        _b0 = b0; _b1 = b1; _b2 = b2; _a1 = a1; _a2 = a2;
    }

    public static BiquadCoefficients Create(double frequency, double q, double gainDb, double sampleRate)
    {
        if (Math.Abs(gainDb) < 0.0005) return new BiquadCoefficients(1, 0, 0, 0, 0);
        var a = Math.Pow(10, gainDb / 40.0);
        var w0 = 2 * Math.PI * frequency / sampleRate;
        var cos = Math.Cos(w0);
        var alpha = Math.Sin(w0) / (2 * q);
        var b0 = 1 + alpha * a;
        var b1 = -2 * cos;
        var b2 = 1 - alpha * a;
        var a0 = 1 + alpha / a;
        var a1 = -2 * cos;
        var a2 = 1 - alpha / a;
        return new BiquadCoefficients(b0 / a0, b1 / a0, b2 / a0, a1 / a0, a2 / a0);
    }

    public double MagnitudeDb(double frequency, double sampleRate)
    {
        var w = 2 * Math.PI * frequency / sampleRate;
        return MagnitudeDb(Math.Cos(w), Math.Sin(w), Math.Cos(2 * w), Math.Sin(2 * w));
    }

    public double MagnitudeDb(double cos1, double sin1, double cos2, double sin2)
    {
        var numRe = _b0 + _b1 * cos1 + _b2 * cos2;
        var numIm = -_b1 * sin1 - _b2 * sin2;
        var denRe = 1 + _a1 * cos1 + _a2 * cos2;
        var denIm = -_a1 * sin1 - _a2 * sin2;
        var num = Math.Sqrt(numRe * numRe + numIm * numIm);
        var den = Math.Sqrt(denRe * denRe + denIm * denIm);
        return den < 1e-12 ? 0 : 20 * Math.Log10(num / den);
    }
}
