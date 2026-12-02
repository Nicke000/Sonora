using System.Text.Encodings.Web;
using System.Text.Json;
using Sonora.Models;

namespace Sonora.Services;

public sealed class SettingsService
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
        PropertyNameCaseInsensitive = true,
    };

    public static string DataDirectory { get; } = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Sonora");

    public static string SettingsPath { get; } = Path.Combine(DataDirectory, "settings.json");

    public AppSettings Settings { get; private set; } = new();

    public void Load()
    {
        try
        {
            Directory.CreateDirectory(DataDirectory);
            if (File.Exists(SettingsPath))
            {
                var json = File.ReadAllText(SettingsPath);
                Settings = JsonSerializer.Deserialize<AppSettings>(json, JsonOptions) ?? new AppSettings();
            }
            else
            {
                Settings = new AppSettings();
            }
        }
        catch (Exception ex)
        {
            Log.Error("读取设置失败，将使用默认设置", ex);
            try
            {
                if (File.Exists(SettingsPath))
                    File.Copy(SettingsPath, SettingsPath + ".broken", true);
            }
            catch { }
            Settings = new AppSettings();
        }

        if (Settings.Presets.Count == 0)
            Settings.Presets = PresetLibrary.CreateBuiltins();

        foreach (var builtin in PresetLibrary.CreateBuiltins())
        {
            if (Settings.Presets.All(p => p.Name != builtin.Name))
                Settings.Presets.Add(builtin);
        }

        if (string.IsNullOrWhiteSpace(Settings.LastPresetId) || Settings.FindPreset(Settings.LastPresetId) == null)
            Settings.LastPresetId = Settings.Presets.FirstOrDefault(p => p.Name == "平直")?.Id ?? Settings.Presets[0].Id;

        NormalizeBuiltins();
    }

    private void NormalizeBuiltins()
    {
        var templates = PresetLibrary.CreateBuiltins();
        foreach (var preset in Settings.Presets)
        {
            if (preset.Gains.Length != 10)
            {
                var gains = new double[10];
                Array.Copy(preset.Gains, gains, Math.Min(10, preset.Gains.Length));
                preset.Gains = gains;
            }

            if (!preset.Builtin) continue;
            var template = templates.FirstOrDefault(t => t.Name == preset.Name);
            if (template == null) continue;
            preset.Gains = (double[])template.Gains.Clone();
            preset.PreampDb = template.PreampDb;
            preset.MasterGainDb = template.MasterGainDb;
            preset.Limiter = template.Limiter;
            preset.Description = template.Description;
            preset.Tag = template.Tag;
            preset.Accent = template.Accent;
        }
    }

    public void Save()
    {
        try
        {
            Directory.CreateDirectory(DataDirectory);
            var json = JsonSerializer.Serialize(Settings, JsonOptions);
            var temp = SettingsPath + ".tmp";
            File.WriteAllText(temp, json);
            if (File.Exists(SettingsPath))
                File.Replace(temp, SettingsPath, null);
            else
                File.Move(temp, SettingsPath);
        }
        catch (Exception ex)
        {
            Log.Error("保存设置失败", ex);
        }
    }

    public void SeedRulesIfEmpty(IReadOnlyList<AudioDeviceInfo> outputs)
    {
        if (Settings.Rules.Count > 0) return;

        var pop = Settings.Presets.FirstOrDefault(p => p.Name == "流行");
        var vocal = Settings.Presets.FirstOrDefault(p => p.Name == "人声清晰");
        var headphone = Settings.Presets.FirstOrDefault(p => p.Name == "耳机沉浸");
        var cinema = Settings.Presets.FirstOrDefault(p => p.Name == "影院");
        var flat = Settings.Presets.FirstOrDefault(p => p.Name == "平直") ?? Settings.Presets.First();

        void Add(string sourceKey, string sourceLabel, string outputId, string outputLabel, Preset? preset)
        {
            if (preset == null) return;
            Settings.Rules.Add(new Rule
            {
                SourceKey = sourceKey,
                SourceLabel = sourceLabel,
                OutputId = outputId,
                OutputLabel = outputLabel,
                PresetId = preset.Id,
                PresetName = preset.Name,
            });
        }

        Add("qqmusic.exe", "QQ音乐", "*", "任意输出", pop);
        Add("cloudmusic.exe", "网易云音乐", "*", "任意输出", pop);
        Add("douyin.exe", "抖音", "*", "任意输出", vocal);
        Add("sodamusic.exe", "汽水音乐", "*", "任意输出", pop);
        Add("msedge.exe", "Microsoft Edge", "*", "任意输出", pop);
        Add("chrome.exe", "Chrome", "*", "任意输出", pop);
        Add("spotify.exe", "Spotify", "*", "任意输出", pop);
        Add("applemusic.exe", "Apple Music", "*", "任意输出", pop);
        Add("kugou.exe", "酷狗音乐", "*", "任意输出", pop);
        Add("kuwo.exe", "酷我音乐", "*", "任意输出", pop);
        Add("qqlive.exe", "腾讯视频", "*", "任意输出", cinema);
        Add("youku.exe", "优酷", "*", "任意输出", cinema);
        Add("qiyiplayer.exe", "爱奇艺", "*", "任意输出", cinema);
        Add("bilibili.exe", "B站", "*", "任意输出", cinema);
        Add("potplayermini64.exe", "PotPlayer", "*", "任意输出", cinema);
        Add("vlc.exe", "VLC", "*", "任意输出", cinema);

        foreach (var device in outputs.Where(d => d.IsOutputCandidate))
        {
            var preset = device.Kind switch
            {
                DeviceKind.Headphone => headphone,
                DeviceKind.Display => cinema,
                _ => pop
            };
            Add("*", "任意来源", device.Id, device.DisplayName, preset);
        }

        Add("*", "任意来源", "*", "任意输出", flat);
        Log.Info($"已生成 {Settings.Rules.Count} 条默认自动切换规则");
    }

    /// <summary>
    /// Seeds exact source × output combinations for the two most common outputs
    /// (one headphone and one speaker) so that the same app can have different
    /// presets depending on what it is playing through.
    /// </summary>
    public void SeedComboRules(IReadOnlyList<AudioDeviceInfo> outputs)
    {
        if (Settings.ComboRulesSeeded) return;

        var headphone = outputs.FirstOrDefault(d => d.IsOutputCandidate && d.Kind == DeviceKind.Headphone);
        var speaker = outputs.FirstOrDefault(d => d.IsOutputCandidate && d.Kind == DeviceKind.Speaker);

        var headphonePreset = Settings.Presets.FirstOrDefault(p => p.Name == "耳机沉浸");
        var popPreset = Settings.Presets.FirstOrDefault(p => p.Name == "流行");
        var vocalPreset = Settings.Presets.FirstOrDefault(p => p.Name == "人声清晰");

        var sources = new (string Key, string Label, Preset? Headphone, Preset? Speaker)[]
        {
            ("qqmusic.exe", "QQ音乐", headphonePreset, popPreset),
            ("cloudmusic.exe", "网易云音乐", headphonePreset, popPreset),
            ("sodamusic.exe", "汽水音乐", headphonePreset, popPreset),
            ("douyin.exe", "抖音", vocalPreset, vocalPreset),
        };

        void AddCombo(string sourceKey, string sourceLabel, AudioDeviceInfo device, Preset? preset)
        {
            if (preset == null) return;
            if (Settings.Rules.Any(r => r.SourceKey == sourceKey && r.OutputId == device.Id)) return;
            Settings.Rules.Add(new Rule
            {
                SourceKey = sourceKey,
                SourceLabel = sourceLabel,
                OutputId = device.Id,
                OutputLabel = device.DisplayName,
                PresetId = preset.Id,
                PresetName = preset.Name,
            });
        }

        foreach (var (key, label, hp, sp) in sources)
        {
            if (headphone != null) AddCombo(key, label, headphone, hp);
            if (speaker != null) AddCombo(key, label, speaker, sp);
        }

        Settings.ComboRulesSeeded = true;
        Save();
        Log.Info("已生成来源 × 输出组合规则");
    }
}
