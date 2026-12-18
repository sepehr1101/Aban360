using System.Reflection;
using System.Text.RegularExpressions;
using Aban360.ReportPool.Persistence.Features.Transactions.Contracts;
using Dapper;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.Configuration;
using Xunit;

public sealed class LegacySubscriptionCardexBalanceTests
{
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void RepairProjectionUsesUnionColumnOrderAndEtlSign(bool hasRemovedBills)
    {
        string query = GetQuery(hasRemovedBills);
        string signedAmount = "IIF(r.type in(1,9) or (r.type=4 and r.elat=1) or (r.type=6 and r.elat =1),1,-1)*r.baha";
        string expected = $"IIF(({signedAmount})<0, 0, {signedAmount}) DebtAmount, IIF(({signedAmount})<0, ({signedAmount})*-1, 0) CreditAmount,";

        Assert.Equal(expected, Normalize(GetRepairProjection(query)));
        Assert.Equal("r.town=@zoneId AND r.radif=@customerNumber AND r.cod_vas NOT IN (4,7,8)", Normalize(GetRepairFilter(query)));
        Assert.Contains("b.baha DebtAmount, 0 CreditAmount,", Normalize(query));
        Assert.Contains("v.pard CreditAmount,", query);
        Assert.Equal(hasRemovedBills, query.Contains(".dbo.HbedBes h"));
    }

    [OldCalcSqlTheory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task RepairAmountsAndRunningBalanceMatchWarehouse(bool hasRemovedBills)
    {
        string query = GetQuery(hasRemovedBills);
        string projection = GetRepairProjection(query).Trim().TrimEnd(',');
        string filter = GetRepairFilter(query);
        string sql = $"""
            SELECT 1 Id, CAST(1000000 AS bigint) DebtAmount, CAST(0 AS bigint) CreditAmount
            UNION ALL
            SELECT 2, 0, 100000
            UNION ALL
            SELECT r.Id, {projection}
            FROM (VALUES
                (3,  2, 1, 200000, 1, 131302, 42),
                (4,  4, 1,  50000, 1, 131302, 42),
                (5,  4, 2,  25000, 1, 131302, 42),
                (6,  1, 0,  10000, 1, 131302, 42),
                (7,  9, 0,   5000, 1, 131302, 42),
                (8,  6, 1,   2000, 1, 131302, 42),
                (9,  6, 2,   1000, 1, 131302, 42),
                (10, 4, 1,  70000, 4, 131302, 42),
                (11, 4, 1,  80000, 7, 131302, 42),
                (12, 4, 1,  90000, 8, 131302, 42),
                (13, 4, 1,  90000, 1, 131301, 42),
                (14, 4, 1,  90000, 1, 131302, 43)
            ) r(Id, type, elat, baha, cod_vas, town, radif)
            WHERE {filter}
            ORDER BY Id;
            """;

        await using SqlConnection connection = new(Environment.GetEnvironmentVariable(OldCalcSqlTheoryAttribute.ConnectionVariable)!);
        BalanceRow[] rows = (await connection.QueryAsync<BalanceRow>(sql, new { zoneId = 131302, customerNumber = 42 })).ToArray();
        Assert.Equal(new[] { 1, 2, 3, 4, 5, 6, 7, 8, 9 }, rows.Select(row => row.Id));
        Assert.Equal(new long[] { 1000000, 0, 0, 50000, 0, 10000, 5000, 2000, 0 }, rows.Select(row => row.DebtAmount));
        Assert.Equal(new long[] { 0, 100000, 200000, 0, 25000, 0, 0, 0, 1000 }, rows.Select(row => row.CreditAmount));
        Assert.Equal(741000L, rows.Sum(row => row.DebtAmount - row.CreditAmount));
    }

    private static string GetRepairProjection(string query) => Extract(query, @"r\.date_bed RegisterDate,\s*(.*?)\s*N'");

    private static string GetRepairFilter(string query) => Extract(query, @"\.dbo\.REPAIR r.*?\bWhere\s+(.*?)\s+Union All");

    private static string Extract(string query, string pattern)
    {
        Match match = Regex.Match(query, pattern, RegexOptions.Singleline | RegexOptions.IgnoreCase);
        Assert.True(match.Success);
        return match.Groups[1].Value;
    }

    private static string Normalize(string value) => Regex.Replace(value.Trim(), @"\s+", " ");

    private static string GetQuery(bool hasRemovedBills)
    {
        Type type = typeof(ISubscriptionEventWithLastDbQueryService).Assembly.GetTypes().Single(candidate =>
            candidate.Name == "SubscriptionEventWithLastDbQueryService" && typeof(ISubscriptionEventWithLastDbQueryService).IsAssignableFrom(candidate));
        object service = Activator.CreateInstance(type, new ConfigurationBuilder().Build())!;
        return (string)type.GetMethod("GetSubscriptionEventsDataQuery", BindingFlags.Instance | BindingFlags.NonPublic)!
            .Invoke(service, ["131302", hasRemovedBills])!;
    }

    private sealed class BalanceRow
    {
        public int Id { get; set; }
        public long DebtAmount { get; set; }
        public long CreditAmount { get; set; }
    }
}
