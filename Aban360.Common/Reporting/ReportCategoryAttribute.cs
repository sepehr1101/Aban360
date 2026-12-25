namespace Aban360.Common.Reporting;

[AttributeUsage(AttributeTargets.Class | AttributeTargets.Method, AllowMultiple = false, Inherited = false)]
public sealed class ReportCategoryAttribute : Attribute
{
    public ReportCategory Category { get; }

    // -1 uses the category policy; 0 disables caching for this report.
    public int CacheMinutes { get; set; } = -1;

    public ReportCategoryAttribute(ReportCategory category)
    {
        Category = category;
    }
}
