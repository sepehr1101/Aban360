using Aban360.Common.Reporting;

namespace Aban360.Common.Caching;

public sealed class ReportCacheOptions
{
    public const string SectionName = "ReportCache";

    public bool Enabled { get; set; } = true;

    public Dictionary<ReportCategory, int> ExpirationMinutes { get; set; } = new()
    {
        [ReportCategory.Statistical] = 15,
        [ReportCategory.Financial] = 2,
        [ReportCategory.Management] = 10,
        [ReportCategory.Performance] = 5,
        [ReportCategory.Historical] = 60,
        [ReportCategory.Operational] = 0
    };
}
