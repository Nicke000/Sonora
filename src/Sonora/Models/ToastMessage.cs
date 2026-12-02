using System.Windows.Media;

namespace Sonora.Models;

public sealed class ToastMessage
{
    public required string Title { get; init; }
    public string Message { get; init; } = "";
    public string Glyph { get; init; } = "\uE73E";
    public string Accent { get; init; } = "#22D3EE";
    public DateTime CreatedAt { get; init; } = DateTime.Now;
    public Guid Id { get; init; } = Guid.NewGuid();
}
