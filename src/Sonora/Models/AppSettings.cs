using System.Text.Json.Serialization;

namespace Sonora.Models;

public sealed class AppSettings
{
    public int Version { get; set; } = 1;
    public string? InputDeviceId { get; set; }
    public string? OutputDeviceId { get; set; }
    public bool AutoSwitch { get; set; } = true;
    public bool Takeover { get; set; } = true;
    public bool KeepTakeover { get; set; }
    public bool AutoSwitchOutput { get; set; }
    public bool Bypass { get; set; }
    public bool StartMinimized { get; set; }
    public bool StartWithWindows { get; set; }
    public bool MinimizeToTray { get; set; } = true;
    public bool ShowToast { get; set; } = true;
    public bool ComboRulesSeeded { get; set; }
    public int BufferMode { get; set; } = 1;
    public double MasterVolume { get; set; } = 1.0;
    public string? LastPresetId { get; set; }
    public string? LastDefaultDeviceId { get; set; }
    public bool WasTakeoverActive { get; set; }
    public string Accent { get; set; } = "#22D3EE";
    public string Theme { get; set; } = "dark";
    public List<Preset> Presets { get; set; } = new();
    public List<Rule> Rules { get; set; } = new();
    public List<string> KnownSourceKeys { get; set; } = new();
    public DateTime LastRun { get; set; } = DateTime.Now;

    public Preset? FindPreset(string? id) => Presets.FirstOrDefault(p => p.Id == id);
}
