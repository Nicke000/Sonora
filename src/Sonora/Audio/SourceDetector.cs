using System.Diagnostics;
using System.Drawing;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using NAudio.CoreAudioApi;
using NAudio.CoreAudioApi.Interfaces;
using Sonora.Models;
using Sonora.Services;

namespace Sonora.Audio;

public sealed class SourceDetector : IDisposable
{
    private readonly MMDeviceEnumerator _enumerator = new();
    private MMDevice? _device;
    private string? _deviceId;
    private readonly Dictionary<string, ImageSource?> _iconCache = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<int, (string? Path, DateTime At)> _pathCache = new();
    private readonly Dictionary<int, DateTime> _seenSince = new();
    private readonly Dictionary<string, SourceInfo> _recent = new(StringComparer.OrdinalIgnoreCase);
    private bool _disposed;

    public string? DeviceId => _deviceId;

    public void SetDevice(string? deviceId)
    {
        if (_deviceId == deviceId && _device != null) return;
        _device?.Dispose();
        _device = null;
        _deviceId = deviceId;
        if (deviceId == null) return;
        try { _device = _enumerator.GetDevice(deviceId); }
        catch { _device = null; }
    }

    public IReadOnlyList<SourceInfo> Poll()
    {
        if (_device == null) return Array.Empty<SourceInfo>();

        var active = new Dictionary<string, (int Pid, float Peak, string Title, string? Path)>(StringComparer.OrdinalIgnoreCase);
        try
        {
            var manager = _device.AudioSessionManager;
            manager.RefreshSessions();
            var sessions = manager.Sessions;
            for (var i = 0; i < sessions.Count; i++)
            {
                AudioSessionControl? session = null;
                try
                {
                    session = sessions[i];
                    var pid = (int)session.GetProcessID;
                    if (pid <= 0 || pid == Environment.ProcessId) continue;
                    if (session.State != AudioSessionState.AudioSessionStateActive) continue;

                    var peak = session.AudioMeterInformation.MasterPeakValue;
                    if (peak < 0.0022f) continue;

                    Process process;
                    try { process = Process.GetProcessById(pid); }
                    catch { continue; }

                    using (process)
                    {
                        var name = process.ProcessName;
                        var key = name.ToLowerInvariant() + ".exe";
                        var title = SafeMainWindowTitle(process);
                        var path = TryGetProcessPath(pid, process);
                        if (!active.TryGetValue(key, out var existing) || peak > existing.Peak)
                            active[key] = (pid, peak, title, path);
                    }
                }
                catch
                {
                    // session vanished
                }
                finally
                {
                    session?.Dispose();
                }
            }
        }
        catch (Exception ex)
        {
            Log.Warn("读取音频会话失败: " + ex.Message);
        }

        var now = DateTime.Now;
        var activePids = active.Values.Select(v => v.Pid).ToHashSet();
        foreach (var pid in _seenSince.Keys.ToList())
            if (!activePids.Contains(pid)) _seenSince.Remove(pid);

        var result = new List<SourceInfo>();
        foreach (var (key, value) in active)
        {
            if (!_seenSince.TryGetValue(value.Pid, out var since))
            {
                since = now;
                _seenSince[value.Pid] = now;
            }
            if ((now - since).TotalMilliseconds < 280) continue;

            var info = BuildInfo(key, value.Pid, value.Peak, value.Title, value.Path);
            result.Add(info);
            _recent[key] = info;
        }

        foreach (var stale in _recent.Where(kv => (now - kv.Value.LastSeen).TotalMinutes > 10).Select(kv => kv.Key).ToList())
            _recent.Remove(stale);

        return result.OrderByDescending(s => s.Peak).ToList();
    }

    public IReadOnlyList<SourceInfo> GetRecent() =>
        _recent.Values.OrderByDescending(s => s.LastSeen).Take(24).ToList();

    private SourceInfo BuildInfo(string key, int pid, float peak, string title, string? path)
    {
        var exeName = Path.GetFileNameWithoutExtension(key);
        var display = FriendlyName(exeName);
        var icon = GetIcon(path);
        return new SourceInfo
        {
            Key = key,
            DisplayName = display,
            Title = title,
            ProcessId = pid,
            Icon = icon,
            Peak = peak,
            IsActive = true,
            LastSeen = DateTime.Now,
        };
    }

    private static string SafeMainWindowTitle(Process process)
    {
        try { return process.MainWindowTitle ?? ""; }
        catch { return ""; }
    }

    private string? TryGetProcessPath(int pid, Process? process = null)
    {
        var now = DateTime.Now;
        if (_pathCache.TryGetValue(pid, out var cached) && (now - cached.At).TotalSeconds < 15)
            return cached.Path;
        try
        {
            process ??= Process.GetProcessById(pid);
            var path = process.MainModule?.FileName;
            _pathCache[pid] = (path, now);
            return path;
        }
        catch
        {
            _pathCache[pid] = (null, now);
            return null;
        }
    }

    private ImageSource? GetIcon(string? path)
    {
        if (string.IsNullOrWhiteSpace(path) || !File.Exists(path)) return null;
        if (_iconCache.TryGetValue(path, out var cached)) return cached;
        ImageSource? source = null;
        try
        {
            using var icon = Icon.ExtractAssociatedIcon(path);
            if (icon != null)
            {
                source = Imaging.CreateBitmapSourceFromHIcon(
                    icon.Handle, System.Windows.Int32Rect.Empty, BitmapSizeOptions.FromEmptyOptions());
                source.Freeze();
            }
        }
        catch { }
        _iconCache[path] = source;
        return source;
    }

    public static string FriendlyName(string exeName)
    {
        var n = exeName.ToLowerInvariant();
        return n switch
        {
            "qqmusic" => "QQ音乐",
            "cloudmusic" => "网易云音乐",
            "douyin" or "douyinlite" or "douyinlive" => "抖音",
            "sodamusic" => "汽水音乐",
            "kugou" => "酷狗音乐",
            "kuwo" => "酷我音乐",
            "spotify" => "Spotify",
            "applemusic" => "Apple Music",
            "msedge" => "Microsoft Edge",
            "chrome" or "360chromex" => "Chrome",
            "firefox" => "Firefox",
            "qqlive" => "腾讯视频",
            "youku" => "优酷",
            "iqiyi" or "qiyiplayer" => "爱奇艺",
            "potplayermini64" or "potplayermini" => "PotPlayer",
            "vlc" => "VLC",
            "foobar2000" => "foobar2000",
            "weixin" => "微信",
            "qq" or "qqnt" => "QQ",
            "discord" => "Discord",
            "telegram" => "Telegram",
            "obs64" => "OBS",
            "bilibili" => "哔哩哔哩",
            "cloudmusicproxy" => "网易云音乐",
            _ => exeName
        };
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        _device?.Dispose();
        _enumerator.Dispose();
    }
}
