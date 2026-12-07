namespace WarehouseShop.Application.Common;

public sealed record ContinuationPage<T>(
    IReadOnlyList<T> Items,
    string? ContinuationToken,
    bool HasMore);
