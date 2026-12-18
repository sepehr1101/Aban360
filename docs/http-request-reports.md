# SystemPool HTTP reports

GET endpoints under `/v1/logging/http-requests`:

| Endpoint | Result / ordering |
| --- | --- |
| `summary` | Total count, 5xx count, average, maximum and sum of processing milliseconds |
| `routes` | Groups by HTTP method and route template, highest maximum duration first |
| `users` | Groups by internal user ID, highest average duration first; null denotes anonymous |
| `slowest` | Individual requests, longest first; includes timestamp, status and TraceId |
| `top-users` | Authenticated identities only, highest request count first |
| `slow-routes` | Matched routes by HTTP method + template, highest mean duration first, excluding 499 |
| `error-rates` | Matched routes with at least one 4xx/5xx error other than 499, highest error rate first |

Dashboard integration: [Persian frontend handoff](frontend-http-request-dashboard.fa.md).
The original four endpoints retain their order and filters. All report rows now
also expose `clientErrorCount` (400–498), `cancelledRequestCount` (499),
`errorCount` (4xx/5xx excluding 499), `completedRequestCount` (count minus 499),
`errorRatePercent`, `serverErrorRatePercent` (both divided by completed count,
zero for no completed requests) and `averageSeconds`.
The `error-rates` endpoint sorts globally before paging; ties prefer the higher
completed count. `slow-routes` and `error-rates` exclude `<unmatched>` because
it does not identify a specific API. `top-users` includes cancelled requests
but excludes missing user identities. Serilog configuration is restored to the
original Error threshold. All seven report endpoints now read typed metrics in
`[Aban360].dbo.HttpRequestMetrics`, independently of Serilog. The old 4XX/5XX
list and detail endpoints continue to read the unchanged `dbo.Logs` source.

All endpoints require authentication and the role configured in
`ApiSettings:AdminRoleName`, and use the existing BaseController response envelope.
Application and persistence services are registered by the existing assembly scans.

`users`, `routes` and `slowest` also return:

| JSON field | Meaning |
| --- | --- |
| `displayName` | Current `User.DisplayName`; in `users` and `slowest`, the row's user; in `routes`, the user of the error referenced by `errorId` |
| `errorId` | Log ID accepted by `GET /v1/logging/errors/{id}`; null when no matching HTTP 400–599 error exists |
| `errorUserId` | User ID recorded on that error; null for anonymous errors or when `errorId` is null |

For grouped rows, the most recently inserted non-499 error metric within the
same filters is the representative. Only paged representatives are correlated
to Serilog using the unique `MetricCorrelationId` property and a one-minute
timestamp tolerance. `errorId` is always the legacy Logs ID, not a metric ID;
it may be null while Serilog's batch is pending or when no matching log exists.
For `slowest`, the representative is the individual request. Routes may include
multiple users; `displayName` identifies the representative metric's user.
Successful requests have a null `errorId`. Anonymous or missing users have a null
`displayName`. Names are read from the user table, not a historical snapshot.
Existing counts, grouping, sorting and pagination are preserved; `serverErrorCount`
still counts only 5xx responses. Error details remain restricted to administrators.

Required query parameters: `FromDate`, `ToDate` in `yyyy/MM/dd` Persian calendar.
Optional: `FromTime`, `ToTime` in `HH:mm` (both default to `00:00`), `UserId`,
`RouteTemplate`, `Page` (default 1), `PageSize` (default 50, maximum 200).
Persian and Arabic digits are accepted. Range is **start-inclusive, end-exclusive**;
to report an entire day, use midnight of the following day as the upper bound.
Maximum interval remains 31 days; the frontend should default to the latest 10
calendar days including today, with the exclusive end at tomorrow's midnight.
Summary ignores pagination; other endpoints include TotalGroups on each row.
An empty page is an empty array (no separate total metadata).

Example: `/v1/logging/http-requests/users?FromDate=1405%2F08%2F01&ToDate=1405%2F08%2F02&PageSize=50`

Durations describe server processing inside the request logging middleware,
not browser/network waiting time. Concurrent requests contribute separately.
Only retained HTTP completion events from the new middleware are included;
health probes, static files, earlier historical logs and dropped/filtered events
are not counted. The independent bounded queue and batch writer can delay
visibility briefly. No historical metrics are reconstructed from incomplete logs.

Time boundaries follow the existing logging reports' timestamp convention:
Gregorian DateTime values without timezone conversion. The production SQL sink
and server timezone must be verified together before interpreting day boundaries.

Deployment: execute `Aban360.SystemPool/Persistence/Scripts/1405_09_27_HttpRequestMetrics.sql`
and then `Aban360.SystemPool/Persistence/Scripts/1405_09_28_HttpRequestMetricsIndexes.sql`
in the Aban360 database before publishing. The scripts are embedded in
FluentMigrator migrations 14050927 and 14050928. Startup migrations are disabled
in this project; the API does not silently create the table. If the table was
already deployed, execute the independent repeatable index script only, preferably
during a maintenance window if the table contains many rows.

Indexes on `dbo.HttpRequestMetrics`:

| Index | Purpose |
| --- | --- |
| `PK_HttpRequestMetrics` (nonclustered `Id`) | Exact lookup of representative error metric |
| `IX_HttpRequestMetrics_TimeStamp_Id` (clustered) | Full-row range access by date for route and individual request reports |
| `IX_HttpRequestMetrics_TimeStamp_Stats` | Narrow time-range covering index for summary and user rankings |
| `IX_HttpRequestMetrics_UserId_TimeStamp` | Equality on user followed by time-range filtering, with status and duration covered |

No index key is added on `RouteTemplate` (`nvarchar(2048)`): it is wide and can
exceed SQL Server's key-length limit; route reports already restrict by the
clustered time range. Evaluate additional route indexing only with representative
execution plans and measured need. The separate legacy `dbo.Logs` table and its
indexes are unchanged; verify an enabled timestamp-leading index exists there
(`LoggingReadIndexes.sql` documents the previous manual setup) for representative
error links. No automatic deletion or backfill.
The writer buffers up to 10,000 records, bulk inserts batches of up to 500, and
never waits for SQL on the request thread. Failed batches and queue overflow
are logged as operational errors; abrupt shutdown/outages can lose telemetry.
This is best-effort analytics, not a financial/audit transaction log.
Aggregation and paging operate on typed metrics; XML is used only to link
representative errors from the selected page to the existing detail endpoint.
Query execution on representative production load remains to be validated.

Run validation: `dotnet run --project tests/Aban360.HttpReports.SmokeTests/Aban360.HttpReports.SmokeTests.csproj`.

The SQL dashboard fixture uses an explicitly supplied test SQL Server connection
(`ABAN360_HTTP_REPORT_TEST_SQL`) and local temporary tables only. Run
`dotnet test tests/Aban360.LogViewing.SmokeTests/Aban360.LogViewing.SmokeTests.csproj`
with that environment variable set to a test connection string to exercise the
same generated SQL against mixed successes, errors, cancelled requests, anonymous
users, date boundaries, legacy 4XX/5XX list/detail SQL and pagination. Without
the variable this case is skipped. `tests/Aban360.LogViewing.SmokeTests/Run-HttpMetricsDocker.ps1`
also provisions a disposable SQL Server and tests both actual migration scripts,
index key/include definitions, repeatability with existing rows, typed user-ID
filtering and the asynchronous bulk writer using the real Aban360 table.

Timeout follow-up: see [the performance review](log-timeouts.fa.md). Optional
filters now produce parameterized predicates only when present, and reports
use `OPTION (RECOMPILE)` for the current
range/filter values. Index scripts remain manual; no production improvement
has been measured by the offline checks.
