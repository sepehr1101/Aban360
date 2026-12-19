using Aban360.Common.Reporting;
using Microsoft.Extensions.Options;
using System.Reflection;

namespace Aban360.Common.Caching;

public sealed class ReportCachePolicy(IOptionsMonitor<ReportCacheOptions> options)
{
    public TimeSpan GetExpiration(MemberInfo report)
    {
        ArgumentNullException.ThrowIfNull(report);

        ReportCacheOptions settings = options.CurrentValue;
        if (!settings.Enabled)
            return TimeSpan.Zero;

        ReportCategoryAttribute? category = report.GetCustomAttribute<ReportCategoryAttribute>(inherit: false);
        if (category is null && report is MethodInfo method)
            category = method.DeclaringType?.GetCustomAttribute<ReportCategoryAttribute>(inherit: false);

        if (category is null || !Enum.IsDefined(category.Category))
            return TimeSpan.Zero;

        int minutes = category.CacheMinutes;
        if (minutes == -1 && !settings.ExpirationMinutes.TryGetValue(category.Category, out minutes))
            return TimeSpan.Zero;

        return minutes > 0 ? TimeSpan.FromMinutes(minutes) : TimeSpan.Zero;
    }
}
