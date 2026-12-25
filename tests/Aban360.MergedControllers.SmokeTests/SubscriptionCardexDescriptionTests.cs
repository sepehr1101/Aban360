using System.Reflection;
using System.Text.RegularExpressions;
using Aban360.ReportPool.Persistence.Features.Transactions.Contracts;
using Dapper;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.Configuration;
using Xunit;

public sealed class SubscriptionCardexDescriptionTests
{
    [Fact]
    public void CardexHeaderUsesPhysicalWaterInstallationDate()
    {
        Type type = typeof(ISubscriptionEventQueryService).Assembly.GetTypes().Single(candidate =>
            candidate.Name == "SubscriptionEventQueryService" && typeof(ISubscriptionEventQueryService).IsAssignableFrom(candidate));
        object service = Activator.CreateInstance(type, new ConfigurationBuilder().Build())!;
        string query = (string)type.GetMethod("GetSubscriptionEventHeaderQuery", BindingFlags.Instance | BindingFlags.NonPublic)!
            .Invoke(service, null)!;

        Assert.Contains("c.PhysicalWaterInstallDateJalali AS WaterInstallationDate", query);
        Assert.DoesNotContain("c.WaterInstallDate AS WaterInstallationDate", query);
        Assert.Contains("[CustomerWarehouse].dbo.Clients c", query);
        Assert.Contains("c.ToDayJalali IS NULL", query);
        Assert.Contains("c.BillId=@billId", query);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void CardexUsesModificationTitleWithoutChangingFinancialProjection(bool hasRemovedBills)
    {
        string query = GetQuery(hasRemovedBills);
        Assert.Contains("IIF(TypeCode=3, N'اصلاحات مثبت' + N' ' + ISNULL(ModifyCauseTitle COLLATE DATABASE_DEFAULT,'')", query);
        Assert.Contains("(Case When TypeCode=8 Then v.Title COLLATE DATABASE_DEFAULT Else TypeId COLLATE DATABASE_DEFAULT End)", query);
        Assert.Contains("+ N' ' + ISNULL(ReturnCauseTitle COLLATE DATABASE_DEFAULT,'')) as [Description]", query);
        Assert.Contains("ISNULL(HouseholdCount, 0) HouseholderNumber", query);
        Assert.Contains("IIF(SumItems<0, 0, SumItems) DebtAmount", query);
        Assert.Contains("IIF(SumItems<0, SumItems*-1, 0) CreditAmount", query);
        Assert.Contains("N'پرداخت' [Description]", query);
        Assert.Equal(hasRemovedBills, query.Contains("N'ابطال قبض' [Description]"));
    }

    [OldCalcSqlTheory]
    [InlineData(true)]
    public async Task DescriptionDistinguishesPositiveModificationFromReturn(bool hasRemovedBills)
    {
        Match match = Regex.Match(GetQuery(hasRemovedBills),
            @"IIF\(TypeCode=3,.*?as \[Description\]", RegexOptions.Singleline | RegexOptions.IgnoreCase);
        Assert.True(match.Success);

        await using SqlConnection connection = new(Environment.GetEnvironmentVariable(OldCalcSqlTheoryAttribute.ConnectionVariable)!);
        string sql = $"""
            SELECT {match.Value}
            FROM (
                SELECT RowId, TypeCode,
                    TypeId COLLATE SQL_Latin1_General_CP1_CI_AS TypeId,
                    ReturnCauseTitle COLLATE Persian_100_CI_AI ReturnCauseTitle,
                    ModifyCauseTitle COLLATE SQL_Latin1_General_CP1_CI_AS ModifyCauseTitle
                FROM (VALUES
                (1, 3, N'برگشتی', N'لوله ترکیدگی', N'علت اصلاح'),
                (2, 3, N'برگشتی', N'لوله ترکیدگی', NULL),
                (3, 5, N'برگشتی', N'لوله ترکیدگی', NULL),
                (4, 1, N'قبض', NULL, NULL),
                (5, 8, N'قبض', NULL, NULL)
                ) source(RowId, TypeCode, TypeId, ReturnCauseTitle, ModifyCauseTitle)
            ) b
            CROSS JOIN (SELECT N'وضعیت کنتور' COLLATE Persian_100_CI_AI Title) v
            ORDER BY b.RowId;
            """;
        Assert.Equal(new[]
        {
            "اصلاحات مثبت علت اصلاح", "اصلاحات مثبت ",
            "برگشتی لوله ترکیدگی", "قبض ", "وضعیت کنتور "
        }, (await connection.QueryAsync<string>(sql)).ToArray());
    }

    private static string GetQuery(bool hasRemovedBills)
    {
        Type type = typeof(ISubscriptionEventQueryService).Assembly.GetTypes().Single(candidate =>
            candidate.Name == "SubscriptionEventQueryService" && typeof(ISubscriptionEventQueryService).IsAssignableFrom(candidate));
        object service = Activator.CreateInstance(type, new ConfigurationBuilder().Build())!;
        return (string)type.GetMethod("GetSubscriptionEventsDataQuery", BindingFlags.Instance | BindingFlags.NonPublic)!
            .Invoke(service, [hasRemovedBills])!;
    }
}
