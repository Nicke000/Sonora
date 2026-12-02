using System.Text.Json.Serialization;
using CommunityToolkit.Mvvm.ComponentModel;

namespace Sonora.Models;

public sealed partial class Preset : ObservableObject
{
    [ObservableProperty] private string _id = Guid.NewGuid().ToString("N");
    [ObservableProperty] private string _name = "新预设";
    [ObservableProperty] private string _description = "";
    [ObservableProperty] private string _tag = "CUSTOM";
    [ObservableProperty] private double[] _gains = new double[10];
    [ObservableProperty] private double _preampDb;
    [ObservableProperty] private double _masterGainDb;
    [ObservableProperty] private bool _limiter = true;
    [ObservableProperty] private bool _builtin;
    [ObservableProperty] private string _accent = "#22D3EE";

    [JsonIgnore]
    public string GainSummary
    {
        get
        {
            var max = Gains.Length == 0 ? 0 : Gains.Max();
            var min = Gains.Length == 0 ? 0 : Gains.Min();
            if (Math.Abs(max) < 0.05 && Math.Abs(min) < 0.05) return "平直";
            return $"{min:+0.0;-0.0;0} ~ {max:+0.0;-0.0;0} dB";
        }
    }

    public Preset Clone() => new()
    {
        Id = Id,
        Name = Name,
        Description = Description,
        Tag = Tag,
        Gains = (double[])Gains.Clone(),
        PreampDb = PreampDb,
        MasterGainDb = MasterGainDb,
        Limiter = Limiter,
        Builtin = Builtin,
        Accent = Accent,
    };

    public void CopyFrom(Preset other)
    {
        Name = other.Name;
        Description = other.Description;
        Tag = other.Tag;
        Gains = (double[])other.Gains.Clone();
        PreampDb = other.PreampDb;
        MasterGainDb = other.MasterGainDb;
        Limiter = other.Limiter;
        Accent = other.Accent;
        OnPropertyChanged(nameof(GainSummary));
    }

    public void SetGain(int index, double value)
    {
        if (index < 0 || index >= Gains.Length) return;
        Gains[index] = Math.Round(Math.Clamp(value, -12, 12), 1);
        OnPropertyChanged(nameof(Gains));
        OnPropertyChanged(nameof(GainSummary));
    }
}
