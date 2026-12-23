using Aban360.ClaimPool.Domain.Features.Request.Dto.Queries;

namespace Aban360.CalculationPool.Domain.Features.Sale.Dto.Output;

public sealed record NewSaleComparisonOutputDto(
    int ZoneId, string FromDate, string ToDate, string TariffDate,
    int TotalCount, int ComparedCount, int MismatchCount, int FailedCount,
    IReadOnlyList<NewSaleComparisonRowDto> Rows)
{
    public string TariffMode => "Current";
}

public sealed record NewSaleComparisonRowDto
{
    public string TrackNumber { get; init; } = string.Empty;
    public int ZoneId { get; init; }
    public int CustomerNumber { get; init; }
    public string CalculationDate { get; init; } = string.Empty;
    public int? UsageId { get; init; }
    public MotherShareDto? InheritedShare { get; init; }
    public long? PreviousAmount { get; init; }
    public long? CurrentAmount { get; init; }
    public long? Difference { get; init; }
    public bool? HasMismatch { get; init; }
    public bool? HasTotalMismatch { get; init; }
    public string? Error { get; init; }
    public IReadOnlyList<NewSaleComparisonItemDto> Items { get; init; } = [];
}

public sealed record NewSaleComparisonItemDto(
    int ItemId, string? ItemTitle, long PreviousAmount, long CurrentAmount, long Difference, bool HasMismatch);

// One archived debit item per tracking number. Amount uses the established ETL rule.
public sealed record NewSaleArchivedItemDto
{
    public string TrackNumber { get; init; } = string.Empty;
    public int CustomerNumber { get; init; }
    public int CustomerCount { get; init; }
    public string FirstDate { get; init; } = string.Empty;
    public string LastDate { get; init; } = string.Empty;
    public int MoshtrakId { get; init; }
    public int RequestCount { get; init; }
    public int ItemId { get; init; }
    public long? PreviousAmount { get; init; }
}
