namespace OrderLab.BuildingBlocks.Api;

public sealed record ApiErrorResponse(
    string Code,
    int Status,
    string Title,
    string CorrelationId,
    string? Detail = null,
    IReadOnlyList<ApiValidationError>? ValidationErrors = null);