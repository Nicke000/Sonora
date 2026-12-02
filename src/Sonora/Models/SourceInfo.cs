using System.Windows.Media;

namespace Sonora.Models;

public sealed class SourceInfo
{
    public required string Key { get; init; }
    public required string DisplayName { get; init; }
    public string? Title { get; init; }
    public int ProcessId { get; init; }
    public ImageSource? Icon { get; init; }
    public float Peak { get; init; }
    public bool IsActive { get; init; }
    public DateTime LastSeen { get; init; } = DateTime.Now;

    public string Initial => string.IsNullOrEmpty(DisplayName) ? "?" : DisplayName[..1].ToUpperInvariant();
}
