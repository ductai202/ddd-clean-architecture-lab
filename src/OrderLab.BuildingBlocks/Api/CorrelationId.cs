namespace OrderLab.BuildingBlocks.Api;

public sealed record CorrelationId
{
    private const int MaxLength = 255;

    private CorrelationId(string value) => Value = value;

    public string Value { get; }

    public static CorrelationId From(string? supplied) => IsSafe(supplied)
        ? new CorrelationId(supplied!)
        : Generate();

    public static CorrelationId Generate() => new(Guid.NewGuid().ToString("N"));

    private static bool IsSafe(string? value) =>
        !string.IsNullOrWhiteSpace(value) &&
        value.Length <= MaxLength &&
        value.All(character => character <= 127);
}