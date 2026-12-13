using System.Reflection;
using Aban360.OldCalcPool.Domain.Features.WaterReturn.Dto.Queries;
using Aban360.OldCalcPool.Persistence.Features.WaterReturn.Queries.Contracts;
using Dapper;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.Configuration;
using Xunit;

public sealed class UnconfirmedReturnCauseTests
{
    [Theory]
    [InlineData("GetUnconfirmedQuery")]
    [InlineData("GetUnconfirmedByCustomerNumberQuery")]
    public void BothQueriesUseTheExistingTitleAlias(string methodName)
    {
        string sql = GetQuery(methodName);
        Assert.Contains("IIF(a.TransactionKind = 3", sql);
        Assert.Contains("a.TransactionKind IS NULL AND a.type = 4 AND a.elat = 1", sql);
        Assert.Contains("ISNULL(NULLIF(a.ModifyCauseTitle, N''), N'اصلاحات مثبت') COLLATE DATABASE_DEFAULT", sql);
        Assert.Contains("r.Title COLLATE DATABASE_DEFAULT) ReturnCauseTitle", sql);
        Assert.Contains("a.elat ReturnCauseId", sql);
    }

    [OldCalcSqlTheory]
    [InlineData("GetUnconfirmedQuery")]
    [InlineData("GetUnconfirmedByCustomerNumberQuery")]
    public async Task CorrectCauseTitleIsReturnedForEachTransactionKind(string methodName)
    {
        SqlConnectionStringBuilder server = new(Environment.GetEnvironmentVariable(OldCalcSqlTheoryAttribute.ConnectionVariable)!)
        {
            InitialCatalog = "master",
            Pooling = false
        };
        await using SqlConnection connection = new(server.ConnectionString);
        await connection.OpenAsync();
        string database = "Aban360UnconfirmedCauseTest_" + Guid.NewGuid().ToString("N");
        try
        {
            await connection.ExecuteAsync($"CREATE DATABASE [{database}]");
            connection.ChangeDatabase(database);
            await connection.ExecuteAsync("""
                SELECT 131302 C0, N'Zone' C2 INTO dbo.T51;
                SELECT 1 C0, N'Usage' C1 INTO dbo.T41;
                SELECT 3 C0, N'Diameter' C1 INTO dbo.T5;
                CREATE TABLE dbo.BillReturnCause (Id int, Code int, Title nvarchar(255) COLLATE Persian_100_CI_AI, RemoveDateTime datetime2 NULL);
                INSERT dbo.BillReturnCause VALUES (1, 1, N'Return cause', NULL), (2, 1, N'Old cause', '2025-01-01');
                SELECT v.Id, v.Id jalase_no, 131302 town, 42 radif, 1 cod_enshab, 3 enshab,
                    '123456' eshtrak, 10 pri_no, 19 today_no, '1405/09/01' pri_date,
                    '1405/09/10' today_date, '1405/09/11' date_bed, 1 ted_ghabs,
                    1 tedad_mas, 0 tedad_tej, 0 tedad_vahd, 1 ted_khane,
                    30 rate, 10 masraf, 9 modat, 1234 baha, 1000 ab_baha, 234 fas_baha,
                    1 operator, 1 elat, v.TransactionKind, v.[type],
                    v.ModifyCauseTitle COLLATE SQL_Latin1_General_CP1_CI_AS ModifyCauseTitle,
                    CAST(NULL AS nvarchar(255)) Description, 0 IsConfirmed, 0 IsDeleted
                INTO dbo.AutoBack
                FROM (VALUES
                    (1, 1, 5, CAST(NULL AS nvarchar(255))),
                    (2, 2, 3, NULL),
                    (3, 3, 4, N'Positive modification cause'),
                    (4, NULL, 4, NULL),
                    (5, NULL, 5, NULL),
                    (6, 3, 4, NULL),
                    (7, 2, 4, N'Ignored modification cause')
                ) v(Id, TransactionKind, [type], ModifyCauseTitle);
                """);
            string sql = GetQuery(methodName)
                .Replace("[Atlas]", $"[{database}]", StringComparison.Ordinal)
                .Replace("[Db70]", $"[{database}]", StringComparison.Ordinal);
            UnconfirmedBillReturnDataOutputDto[] rows = (await connection.QueryAsync<UnconfirmedBillReturnDataOutputDto>(
                sql, new { ZoneId = 131302, CustomerNumber = 42, billId = "1234567890123" }))
                .OrderBy(row => row.MinutesNumber).ToArray();
            Assert.Equal(new[]
            {
                "Return cause", "Return cause", "Positive modification cause",
                "اصلاحات مثبت", "Return cause", "اصلاحات مثبت", "Return cause"
            }, rows.Select(row => row.ReturnCauseTitle));
            Assert.All(rows, row => Assert.Equal(1, row.ReturnCauseId));
        }
        finally
        {
            connection.ChangeDatabase("master");
            await connection.ExecuteAsync($"DROP DATABASE IF EXISTS [{database}]");
        }
    }

    private static string GetQuery(string methodName)
    {
        Type type = typeof(IAutoBackQueryService).Assembly.GetTypes().Single(candidate =>
            candidate.Name == "AutoBackQueryService" && typeof(IAutoBackQueryService).IsAssignableFrom(candidate));
        object service = Activator.CreateInstance(type, new ConfigurationBuilder().Build())!;
        return (string)type.GetMethod(methodName, BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(service, null)!;
    }
}
