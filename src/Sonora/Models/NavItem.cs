using System.Windows.Media;

namespace Sonora.Models;

public sealed class NavItem
{
    public required string Key { get; init; }
    public required string Label { get; init; }
    public required string Subtitle { get; init; }
    public required Geometry Icon { get; init; }
}
