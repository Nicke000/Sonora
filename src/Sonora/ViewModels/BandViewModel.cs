using CommunityToolkit.Mvvm.ComponentModel;

namespace Sonora.ViewModels;

public sealed partial class BandViewModel : ObservableObject
{
    public required int Index { get; init; }
    public required string Label { get; init; }
    public required double Frequency { get; init; }
    public double Q { get; init; } = 1.4;

    [ObservableProperty] private double _gain;

    public event EventHandler? GainChanged;

    partial void OnGainChanged(double value)
    {
        OnPropertyChanged(nameof(GainText));
        GainChanged?.Invoke(this, EventArgs.Empty);
    }

    public string GainText => Gain.ToString("+0.0;-0.0;0.0") + " dB";
}
