namespace Sonora.Models;

public sealed class SourceOption
{
    public required string Key { get; init; }
    public required string Label { get; init; }
    public bool IsCustom { get; init; }

    public override string ToString() => Label;
}

public static class SourceCatalog
{
    /// <summary>Common Windows apps offered in the rule editor. Key = process name.</summary>
    public static readonly (string Key, string Label)[] Common =
    {
        ("*", "任意应用"),
        ("qqmusic.exe", "QQ音乐"),
        ("sodamusic.exe", "汽水音乐"),
        ("cloudmusic.exe", "网易云音乐"),
        ("spotify.exe", "Spotify"),
        ("applemusic.exe", "Apple Music"),
        ("kugou.exe", "酷狗音乐"),
        ("kuwo.exe", "酷我音乐"),
        ("chrome.exe", "Chrome"),
        ("msedge.exe", "Microsoft Edge"),
        ("douyin.exe", "抖音"),
        ("qqlive.exe", "腾讯视频"),
        ("youku.exe", "优酷"),
        ("qiyiplayer.exe", "爱奇艺"),
        ("bilibili.exe", "B站"),
        ("potplayermini64.exe", "PotPlayer"),
        ("vlc.exe", "VLC"),
        ("foobar2000.exe", "foobar2000"),
        ("weixin.exe", "微信"),
        ("qq.exe", "QQ"),
    };
}
