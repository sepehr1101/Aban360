using System.Globalization;
using System.Reflection;

namespace Aban360.Common.Caching;

public sealed class ReportQueryCache(IQueryCache cache, ReportCachePolicy policy)
{
    // Input must include every value affecting the result, including the effective access scope.
    // Cached results are shared; callers must copy mutable results before exposing them.
    public Task<TResult> GetOrCreateAsync<TInput, TResult>(
        MemberInfo report,
        TInput input,
        Func<TInput, CancellationToken, Task<TResult>> create,
        CancellationToken cancellationToken)
        where TInput : notnull
        where TResult : notnull
    {
        cancellationToken.ThrowIfCancellationRequested();
        TimeSpan expiration = policy.GetExpiration(report);
        if (expiration == TimeSpan.Zero)
            return create(input, cancellationToken);

        string identity = report is Type type
            ? type.AssemblyQualifiedName!
            : $"{report.DeclaringType?.AssemblyQualifiedName}:{report}";
        // A changed TTL must not reuse entries created with the previous policy.
        string operation = $"Report:{identity}:{expiration.Ticks.ToString(CultureInfo.InvariantCulture)}";
        return cache.GetOrCreateAsync(operation, input, expiration, create, cancellationToken);
    }
}
