namespace OrderLab.BuildingBlocks.Api;

public sealed record ApiValidationError
{
    public ApiValidationError(string field, IReadOnlyList<string> messages)
    {
        Field = string.IsNullOrWhiteSpace(field) ? throw new ArgumentException("A field is required.", nameof(field)) : field;
        Messages = messages is null ? throw new ArgumentNullException(nameof(messages)) : messages.ToArray();
    }

    public string Field { get; }

    public IReadOnlyList<string> Messages { get; }
}