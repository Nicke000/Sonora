namespace Sonora.Models;

public sealed class EqBandDefinition
{
    public required double Frequency { get; init; }
    public required string Label { get; init; }
    public double Q { get; init; } = 0.8;

    public static readonly EqBandDefinition[] All =
    {
        new() { Frequency = 20,    Label = "20" },
        new() { Frequency = 50,    Label = "50" },
        new() { Frequency = 100,   Label = "100" },
        new() { Frequency = 200,   Label = "200" },
        new() { Frequency = 500,   Label = "500" },
        new() { Frequency = 1000,  Label = "1K" },
        new() { Frequency = 2000,  Label = "2K" },
        new() { Frequency = 5000,  Label = "5K" },
        new() { Frequency = 10000, Label = "10K" },
        new() { Frequency = 20000, Label = "20K" },
    };
}
