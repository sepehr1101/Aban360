using Aban360.Common.Db.Dapper;
using Aban360.SystemPool.Domain.Features.Logging.Dto.Input;
using Aban360.SystemPool.Domain.Features.Logging.Dto.Output;
using Aban360.SystemPool.Persistence.Features.Logging.Queries.Contracts;
using Dapper;
using Microsoft.Extensions.Configuration;
using Microsoft.Data.SqlClient;

namespace Aban360.SystemPool.Persistence.Features.Logging.Queries.Implementations;

internal sealed class HttpRequestReportQueryService(IConfiguration configuration)
    : AbstractBaseConnection(configuration), IHttpRequestReportQueryService
{
    public async Task<IEnumerable<HttpRequestReportOutput>> Get(DateTime from, DateTime to,
        HttpRequestReportInput input, HttpRequestReportKind kind, CancellationToken cancellationToken)
    {
        string sql = BuildSql(kind, input.UserId is not null, input.RouteTemplate is not null);
        // SQL Server can truncate a string longer than 36 characters when converting it
        // to uniqueidentifier. Parse the entire value first; invalid IDs match no rows.
        Guid? userId = Guid.TryParse(input.UserId, out Guid parsedUserId) ? parsedUserId : null;
        using SqlConnection connection = _sqlConnection;
        return await connection.QueryAsync<HttpRequestReportOutput>(new CommandDefinition(sql, new
        {
            from, to, UserId = userId, input.RouteTemplate, input.PageSize,
            offset = ((long)input.Page - 1) * input.PageSize,
            template = "HTTP {RequestMethod} {RouteTemplate} completed {StatusCode} in {ElapsedMilliseconds} ms; TraceId {TraceId}; UserId {UserId}"
        }, cancellationToken: cancellationToken));
    }

    internal static string BuildSql(HttpRequestReportKind kind, bool filterUser, bool filterRoute)
    {
        if (!Enum.IsDefined(kind)) throw new ArgumentOutOfRangeException(nameof(kind));
        bool groupByRoute = kind is HttpRequestReportKind.Routes or HttpRequestReportKind.SlowRoutes or HttpRequestReportKind.ErrorRates;
        string group = kind switch
        {
            HttpRequestReportKind.Routes or HttpRequestReportKind.SlowRoutes or HttpRequestReportKind.ErrorRates => "RequestMethod, RouteTemplate",
            HttpRequestReportKind.Users or HttpRequestReportKind.TopUsers => "UserId",
            _ => ""
        };
        const string errorId = "MAX(CASE WHEN StatusCode BETWEEN 400 AND 599 AND StatusCode <> 499 THEN Id END) ErrorMetricId,";
        string aggregate = $"""
            SELECT {(group == "UserId" ? "CONVERT(nvarchar(36), UserId) UserId," : group.Length > 0 ? group + "," : "")}
                COUNT_BIG(*) RequestCount,
                {(kind != HttpRequestReportKind.Summary ? errorId : "")}
                COALESCE(SUM(CONVERT(bigint, CASE WHEN StatusCode BETWEEN 500 AND 599 THEN 1 ELSE 0 END)),0) ServerErrorCount,
                COALESCE(SUM(CONVERT(bigint, CASE WHEN StatusCode BETWEEN 400 AND 498 THEN 1 ELSE 0 END)),0) ClientErrorCount,
                COALESCE(SUM(CONVERT(bigint, CASE WHEN StatusCode = 499 THEN 1 ELSE 0 END)),0) CancelledRequestCount,
                COALESCE(AVG(Elapsed),0) AverageMilliseconds,
                COALESCE(MAX(Elapsed),0) MaximumMilliseconds,
                COALESCE(SUM(Elapsed),0) TotalMilliseconds
            FROM Filtered
            {(group.Length > 0 ? "GROUP BY " + group : "")}
            {(kind == HttpRequestReportKind.ErrorRates ? "HAVING SUM(CONVERT(bigint, CASE WHEN StatusCode BETWEEN 400 AND 599 AND StatusCode <> 499 THEN 1 ELSE 0 END)) > 0" : "")}
            """;
        string selection = kind == HttpRequestReportKind.Requests
            ? "SELECT Id, CASE WHEN StatusCode BETWEEN 400 AND 599 THEN Id END ErrorMetricId, TimeStamp, RequestMethod, RouteTemplate, CONVERT(nvarchar(36), UserId) UserId, TraceId, StatusCode, Elapsed AverageMilliseconds, Elapsed MaximumMilliseconds, Elapsed TotalMilliseconds, CONVERT(bigint,1) RequestCount, CONVERT(bigint,CASE WHEN StatusCode BETWEEN 500 AND 599 THEN 1 ELSE 0 END) ServerErrorCount, CONVERT(bigint,CASE WHEN StatusCode BETWEEN 400 AND 498 THEN 1 ELSE 0 END) ClientErrorCount, CONVERT(bigint,CASE WHEN StatusCode = 499 THEN 1 ELSE 0 END) CancelledRequestCount FROM Filtered"
            : aggregate;
        string order = kind switch
        {
            HttpRequestReportKind.Requests => "r.MaximumMilliseconds DESC, r.Id DESC",
            HttpRequestReportKind.Routes => "r.MaximumMilliseconds DESC, r.RequestMethod, r.RouteTemplate",
            HttpRequestReportKind.Users => "r.AverageMilliseconds DESC, r.UserId",
            HttpRequestReportKind.TopUsers => "r.RequestCount DESC, r.UserId",
            HttpRequestReportKind.SlowRoutes => "r.AverageMilliseconds DESC, r.RequestMethod, r.RouteTemplate",
            HttpRequestReportKind.ErrorRates => "CONVERT(float, r.ClientErrorCount + r.ServerErrorCount) / NULLIF(r.RequestCount - r.CancelledRequestCount, 0) DESC, r.RequestCount - r.CancelledRequestCount DESC, r.RequestMethod, r.RouteTemplate",
            _ => "r.RequestCount DESC"
        };
        bool includeDetails = kind != HttpRequestReportKind.Summary;
        string userId = groupByRoute ? "error.UserId" : "TRY_CONVERT(uniqueidentifier, r.UserId)";
        string additionalFilter = kind switch
        {
            HttpRequestReportKind.TopUsers => "AND UserId IS NOT NULL",
            HttpRequestReportKind.SlowRoutes => "AND RouteTemplate <> '<unmatched>' AND StatusCode <> 499",
            HttpRequestReportKind.ErrorRates => "AND RouteTemplate <> '<unmatched>'",
            _ => ""
        };
        // Rank and page the native metrics first. Only the representative errors on the
        // current page are correlated to existing Serilog IDs for legacy detail links.
        string details = includeDetails ? $$"""
            LEFT JOIN [Aban360].dbo.HttpRequestMetrics error ON error.Id = r.ErrorMetricId
            LEFT JOIN [Aban360].UserPool.[User] u ON u.Id = {{userId}}
            OUTER APPLY (
                SELECT MAX(l.Id) ErrorId
                FROM [Aban360].dbo.Logs l
                CROSS APPLY (VALUES (TRY_CONVERT(xml, l.Properties))) p(XmlProperties)
                WHERE error.Id IS NOT NULL
                  AND l.TimeStamp >= DATEADD(minute, -1, error.TimeStamp)
                  AND l.TimeStamp < DATEADD(minute, 1, error.TimeStamp)
                  AND l.MessageTemplate = @template
                  AND TRY_CONVERT(uniqueidentifier, p.XmlProperties.value('(properties/property[@key="MetricCorrelationId"]/text())[1]', 'nvarchar(64)')) = error.CorrelationId
            ) legacy
            """ : "";
        return $$"""
            WITH Filtered AS (
                SELECT Id, TimeStamp, RequestMethod, RouteTemplate, UserId, TraceId,
                    StatusCode, ElapsedMilliseconds Elapsed
                FROM [Aban360].dbo.HttpRequestMetrics
                WHERE TimeStamp >= @from AND TimeStamp < @to
                  {{(filterUser ? "AND UserId = @UserId" : "")}}
                  {{(filterRoute ? "AND RouteTemplate = @RouteTemplate" : "")}}
                  {{additionalFilter}}
            ), Results AS ({{selection}}), Paged AS (
                SELECT r.*, COUNT_BIG(*) OVER() TotalGroups
                FROM Results r
                ORDER BY {{order}} OFFSET @offset ROWS FETCH NEXT @PageSize ROWS ONLY
            )
            SELECT {{(includeDetails ? "r.*, legacy.ErrorId, CASE WHEN legacy.ErrorId IS NOT NULL THEN CONVERT(nvarchar(36), error.UserId) END ErrorUserId, u.DisplayName" : "r.*")}}
            FROM Paged r
            {{details}}
            ORDER BY {{order}}
            OPTION (RECOMPILE);
            """;
    }
}
