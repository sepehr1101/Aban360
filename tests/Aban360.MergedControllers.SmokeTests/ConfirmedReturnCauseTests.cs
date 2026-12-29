using System.Reflection;
using Aban360.OldCalcPool.Persistence.Features.Processing.Queries.Contracts;
using Aban360.OldCalcPool.Domain.Features.WaterReturn.Dto.Queries;
using Dapper;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.Configuration;
using Xunit;

public sealed class ConfirmedReturnCauseTests
{
    private static string Query()
    {
        Type type = typeof(IBedBesQueryService).Assembly.GetTypes().Single(t =>
            t.Name == "BedBesQueryService" && typeof(IBedBesQueryService).IsAssignableFrom(t));
        object service = Activator.CreateInstance(type, new ConfigurationBuilder().Build())!;
        return (string)type.GetMethod("GetReturnedBedBesDateLockQuery", BindingFlags.NonPublic | BindingFlags.Instance)!
            .Invoke(service, new object[] { "Region" })!;
    }

    [Fact]
    public void QueryPreservesTheConfirmedListContract()
    {
        string sql = Query();
        Assert.Contains("r.elat ReturnCauseId", sql);
        Assert.Contains("END ReturnCauseTitle", sql);
        Assert.Contains("r.[type] = '4' AND r.elat = 1", sql);
        Assert.Contains("ELSE rc.Title COLLATE DATABASE_DEFAULT", sql);
        Assert.Contains("b.ModifyCauseTitle", sql);
        Assert.DoesNotContain("Atlas", sql);
    }

    [OldCalcSqlTheory]
    [InlineData(140000)]
    public async Task DistinguishesRealReturnsAndPositiveCorrections(int zoneId)
    {
        using SqlConnection db = new(Environment.GetEnvironmentVariable(OldCalcSqlTheoryAttribute.ConnectionVariable)!);
        await db.OpenAsync();
        const string setup = """
            SELECT @zoneId town,42 radif,'A' name,'B' family,'C' address,'123456789' bill_id,0 fix_mas INTO #members;
            SELECT @zoneId town,'1405/01/01' date_check INTO #variab;
            SELECT 1 C0,'Usage' C1 INTO #T41;
            SELECT 1 C0,'Branch' C1 INTO #T7;
            SELECT @zoneId C0,'Zone' C2 INTO #T51;
            SELECT 1 Id,N'لوله ترکیدگی' COLLATE Persian_100_CI_AI Title INTO #BillReturnCause;
            SELECT id,@zoneId town,42 radif,1 cod_enshab,1 noe_va,1 elat,t [type],id jalase_no,
                '1405/03/01' date_bed,'1405/01/01' pri_date,'1405/02/01' today_date,
                1 pri_no,2 today_no,1 masraf,1 rate,0 pard,id*100 baha,1 mamor,1 tedad_mas,
                0 tedad_tej,1 tedad_vahd,0 ted_khane,30 modat,1 ted_ghabs INTO #REPAIR
            FROM (VALUES (1,5),(2,4),(3,4),(4,4),(5,4),(6,3)) v(id,t);
            SELECT @zoneId ZoneId,42 CustomerNumber,3 TypeCode,'1405/03/01' RegisterDay,
                '1405/01/01' PreviousDay,'1405/02/01' NextDay,amount SumItems,title ModifyCauseTitle INTO #Bills
            FROM (VALUES (200,N'اصلاح قرائت'),(300,N'علت کاردکس'),(400,N' '),(500,N'A'),(500,N'B')) v(amount,title);
            """;
        string sql = Query();
        foreach (string source in new[] { "Region", "Db70", "CustomerWarehouse" })
            sql = sql.Replace($"[{source}].dbo.", "#");
        ReturnedBillsOutputDto[] rows = (await db.QueryAsync<ReturnedBillsOutputDto>(setup + Environment.NewLine + sql, new { zoneId }))
            .OrderBy(row => row.Id).ToArray();
        Assert.Equal(new[] { "لوله ترکیدگی", "اصلاحات مثبت اصلاح قرائت", "اصلاحات مثبت علت کاردکس", "اصلاحات مثبت", "اصلاحات مثبت", "لوله ترکیدگی" },
            rows.Select(row => row.ReturnCauseTitle));
        Assert.All(rows, row => Assert.Equal(1, row.ReturnCauseId));
    }
}
