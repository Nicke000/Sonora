using System.Diagnostics;
using NAudio.CoreAudioApi;
using Sonora.Models;
using Sonora.Services;

namespace Sonora.Audio;

public sealed class DeviceService : IDisposable
{
    private readonly MMDeviceEnumerator _enumerator = new();
    private bool _disposed;

    public string? DefaultRenderId
    {
        get
        {
            try
            {
                using var d = _enumerator.GetDefaultAudioEndpoint(DataFlow.Render, Role.Multimedia);
                return d.ID;
            }
            catch { return null; }
        }
    }

    public List<AudioDeviceInfo> GetRenderDevices()
    {
        var result = new List<AudioDeviceInfo>();
        try
        {
            foreach (var device in _enumerator.EnumerateAudioEndPoints(DataFlow.Render, DeviceState.Active))
            {
                try
                {
                    var info = CreateInfo(device);
                    if (info != null) result.Add(info);
                }
                finally
                {
                    device.Dispose();
                }
            }
        }
        catch (Exception ex)
        {
            Log.Warn("枚举音频设备失败: " + ex.Message);
        }

        var defaultId = DefaultRenderId;
        foreach (var d in result) d.IsDefault = d.Id == defaultId;
        return result
            .OrderByDescending(d => d.IsDefault)
            .ThenBy(d => d.IsVirtual)
            .ThenBy(d => d.DisplayName)
            .ToList();
    }

    public AudioDeviceInfo? FindBestInput(IEnumerable<AudioDeviceInfo> devices)
    {
        return devices
            .Where(d => d.IsInputCandidate)
            .OrderByDescending(InputScore)
            .FirstOrDefault();
    }

    public AudioDeviceInfo? FindBestOutput(IEnumerable<AudioDeviceInfo> devices, string? preferredId = null)
    {
        var physical = devices.Where(d => d.IsOutputCandidate).ToList();
        if (physical.Count == 0) return null;
        if (preferredId != null)
        {
            var preferred = physical.FirstOrDefault(d => d.Id == preferredId);
            if (preferred != null) return preferred;
        }
        var def = physical.FirstOrDefault(d => d.IsDefault);
        if (def != null) return def;
        return physical.OrderBy(d => d.Kind == DeviceKind.Display ? 1 : 0).FirstOrDefault();
    }

    public MMDevice? GetDevice(string id)
    {
        try { return _enumerator.GetDevice(id); }
        catch { return null; }
    }

    public string? GetFriendlyName(string id)
    {
        try
        {
            using var d = _enumerator.GetDevice(id);
            return d.FriendlyName;
        }
        catch { return null; }
    }

    public bool SetDefault(string deviceId) => PolicyConfig.SetDefaultDevice(deviceId);

    public void OpenSoundSettings() => OpenUri("ms-settings:sound");
    public void OpenAppVolumeSettings() => OpenUri("ms-settings:apps-volume");
    public void OpenLegacySoundPanel() => OpenUri("mmsys.cpl");

    private static void OpenUri(string uri)
    {
        try
        {
            Process.Start(new ProcessStartInfo(uri) { UseShellExecute = true });
        }
        catch (Exception ex)
        {
            Log.Warn("打开系统设置失败: " + ex.Message);
        }
    }

    private static AudioDeviceInfo? CreateInfo(MMDevice device)
    {
        try
        {
            var friendly = device.FriendlyName;
            var endpoint = friendly;
            var description = friendly;
            var open = friendly.IndexOf(" (", StringComparison.Ordinal);
            if (open > 0 && friendly.EndsWith(")", StringComparison.Ordinal))
            {
                endpoint = friendly[..open].Trim();
                description = friendly[(open + 2)..^1].Trim();
            }

            var sampleRate = 48000;
            var channels = 2;
            var bits = 32;
            try
            {
                using var client = device.AudioClient;
                var fmt = client.MixFormat;
                sampleRate = fmt.SampleRate;
                channels = fmt.Channels;
                bits = fmt.BitsPerSample;
            }
            catch { }

            var kind = DetectKind(endpoint, description);
            var isVirtual = IsVirtualName(endpoint) || IsVirtualName(description);
            var inputCandidate = isVirtual && !description.Contains("FxSound", StringComparison.OrdinalIgnoreCase)
                                          && !description.Contains("VoiceMeeter", StringComparison.OrdinalIgnoreCase);
            var outputCandidate = !isVirtual;

            return new AudioDeviceInfo
            {
                Id = device.ID,
                Name = endpoint,
                EndpointName = endpoint,
                Description = description,
                Kind = isVirtual ? DeviceKind.Virtual : kind,
                IsVirtual = isVirtual,
                SampleRate = sampleRate,
                Channels = channels,
                Bits = bits,
                IsInputCandidate = inputCandidate,
                IsOutputCandidate = outputCandidate,
            };
        }
        catch
        {
            return null;
        }
    }

    private static int InputScore(AudioDeviceInfo d)
    {
        var text = (d.Name + " " + d.Description).ToLowerInvariant();
        var score = 0;
        if (text.Contains("网易虚拟")) score += 100;
        if (text.Contains("cable input")) score += 90;
        if (text.Contains("vb-audio") || text.Contains("virtual audio cable")) score += 80;
        if (text.Contains("虚拟") || text.Contains("virtual")) score += 50;
        if (text.Contains("fxSound".ToLowerInvariant())) score -= 120;
        if (text.Contains("voicemeeter")) score -= 40;
        if (d.SampleRate >= 48000) score += 5;
        return score;
    }

    public static bool IsVirtualName(string text)
    {
        if (string.IsNullOrWhiteSpace(text)) return false;
        var t = text.ToLowerInvariant();
        return t.Contains("虚拟") || t.Contains("virtual") || t.Contains("cable") ||
               t.Contains("vb-audio") || t.Contains("voicemeeter") || t.Contains("fxSound".ToLowerInvariant());
    }

    private static DeviceKind DetectKind(string endpoint, string description)
    {
        var t = (endpoint + " " + description).ToLowerInvariant();
        if (t.Contains("耳机") || t.Contains("headphone") || t.Contains("headset") || t.Contains("h10") || t.Contains("earphone"))
            return DeviceKind.Headphone;
        if (t.Contains("hdmi") || t.Contains("display") || t.Contains("h27") || t.Contains("monitor"))
            return DeviceKind.Display;
        if (t.Contains("usb"))
            return DeviceKind.Usb;
        if (t.Contains("speaker") || t.Contains("扬声器") || t.Contains("音响") || t.Contains("realtek"))
            return DeviceKind.Speaker;
        return DeviceKind.Other;
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        _enumerator.Dispose();
    }
}
