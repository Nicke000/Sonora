using System.Text.Json.Serialization;
using CommunityToolkit.Mvvm.ComponentModel;

namespace Sonora.Models;

public sealed partial class Rule : ObservableObject
{
    [ObservableProperty] private string _id = Guid.NewGuid().ToString("N");
    [ObservableProperty] private string _sourceKey = "*";
    [ObservableProperty] private string _sourceLabel = "任意来源";
    [ObservableProperty] private string _outputId = "*";
    [ObservableProperty] private string _outputLabel = "任意输出";
    [ObservableProperty] private string _presetId = "";
    [ObservableProperty] private string _presetName = "";
    [ObservableProperty] private bool _enabled = true;

    public Rule Clone() => new()
    {
        Id = Id,
        SourceKey = SourceKey,
        SourceLabel = SourceLabel,
        OutputId = OutputId,
        OutputLabel = OutputLabel,
        PresetId = PresetId,
        PresetName = PresetName,
        Enabled = Enabled,
    };

    [JsonIgnore]
    public string ComboText => $"{SourceLabel}  ×  {OutputLabel}";
}
