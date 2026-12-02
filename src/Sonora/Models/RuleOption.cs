namespace Sonora.Models;

public sealed class RuleOption
{
    public required string Id { get; init; }
    public required string Label { get; init; }
    public bool IsAny { get; init; }

    public override string ToString() => Label;
}
