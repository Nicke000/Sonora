using System.Windows.Media;

namespace Sonora.Models;

public enum DeviceKind
{
    Speaker,
    Headphone,
    Display,
    Usb,
    Virtual,
    Other
}

public sealed class AudioDeviceInfo
{
    public required string Id { get; init; }
    public required string Name { get; init; }
    public required string EndpointName { get; init; }
    public required string Description { get; init; }
    public DeviceKind Kind { get; init; }
    public bool IsVirtual { get; init; }
    public bool IsDefault { get; set; }
    public int SampleRate { get; init; }
    public int Channels { get; init; }
    public int Bits { get; init; }
    public bool IsInputCandidate { get; init; }
    public bool IsOutputCandidate { get; init; }

    public string DisplayName => string.IsNullOrWhiteSpace(Description) ? Name : Description;

    public string FormatText => $"{SampleRate / 1000.0:0.#} kHz · {Channels} ch · {Bits} bit";

    public string KindText => Kind switch
    {
        DeviceKind.Headphone => "耳机",
        DeviceKind.Speaker => "音响",
        DeviceKind.Display => "显示器",
        DeviceKind.Usb => "USB 音频",
        DeviceKind.Virtual => "虚拟设备",
        _ => "音频设备"
    };

    public Geometry? IconGeometry => Kind switch
    {
        DeviceKind.Headphone => (Geometry?)Geometry.Parse("M4,13 A8,8 0 0 1 20,13 M4,13 L4,18 A2,2 0 0 0 6,20 L7,20 L7,13 L4,13 M20,13 L20,18 A2,2 0 0 1 18,20 L17,20 L17,13 L20,13"),
        DeviceKind.Speaker => (Geometry?)Geometry.Parse("M4,9 L8,9 L13,5 L13,19 L8,15 L4,15 Z M17,8 A5,5 0 0 1 17,16 M19.5,5.5 A9,9 0 0 1 19.5,18.5"),
        DeviceKind.Display => (Geometry?)Geometry.Parse("M3,5 L21,5 L21,17 L3,17 Z M8,21 L16,21 M12,17 L12,21"),
        DeviceKind.Usb => (Geometry?)Geometry.Parse("M12,2 L12,22 M8,6 L12,2 L16,6 M6,14 L12,14 M18,14 L12,14 M9,17 L12,22 L15,17"),
        DeviceKind.Virtual => (Geometry?)Geometry.Parse("M4,7 L20,7 L20,17 L4,17 Z M8,11 L8,13 M12,10 L12,14 M16,11 L16,13"),
        _ => (Geometry?)Geometry.Parse("M4,9 L8,9 L13,5 L13,19 L8,15 L4,15 Z")
    };

    public override string ToString() => DisplayName;
}
