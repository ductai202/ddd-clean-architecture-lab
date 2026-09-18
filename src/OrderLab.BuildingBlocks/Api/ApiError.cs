namespace OrderLab.BuildingBlocks.Api;

public sealed record ApiError
{
    public ApiError(string code, int status, string title, string? detail = null)
    {
        Code = string.IsNullOrWhiteSpace(code) ? throw new ArgumentException("A code is required.", nameof(code)) : code;
        Status = status;
        Title = string.IsNullOrWhiteSpace(title) ? throw new ArgumentException("A title is required.", nameof(title)) : title;
        Detail = detail;
    }

    public string Code { get; }

    public int Status { get; }

    public string Title { get; }

    public string? Detail { get; }
}