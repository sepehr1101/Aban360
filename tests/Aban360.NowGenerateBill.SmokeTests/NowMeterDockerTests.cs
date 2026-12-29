using Aban360.OldCalcPool.Persistence.Features.Processing.Queries.Contracts;
using Dapper;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.Configuration;
using Xunit;

public sealed class NowMeterDockerTests
{
    private const string Variable = "ABAN360_NOW_METER_DOCKER_SQL";

    public sealed class DockerFactAttribute : FactAttribute
    {
        public DockerFactAttribute()
        {
            if (string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable(Variable)))
                Skip = "Use Run-NowMeter-Docker.ps1";
        }
    }

    [DockerFact]
    public async Task LatestActiveBillDeterminesMeterState()
    {
        using SqlConnection db = new(Environment.GetEnvironmentVariable(Variable)!);
        await db.OpenAsync();
        Assert.StartsWith("127.0.0.1,", db.DataSource);
        Assert.Equal(0, await db.ExecuteScalarAsync<int>("SELECT COUNT(*) FROM sys.databases WHERE database_id > 4"));
        Type type = typeof(IBedBesQueryService).Assembly.GetType(
            "Aban360.OldCalcPool.Persistence.Features.Processing.Queries.Implementations.BedBesQueryService", true)!;
        IBedBesQueryService service = (IBedBesQueryService)Activator.CreateInstance(type, new ConfigurationBuilder().Build())!;
        foreach ((int zone, string name) in new[] { (140000, "140000"), (140001, "Abfar") })
        {
            await db.ExecuteAsync($"CREATE DATABASE [{name}]");
            await db.ExecuteAsync($"""
                CREATE TABLE [{name}].dbo.bed_bes(id int PRIMARY KEY, town int, radif int,
                    date_bed varchar(10), del bit, cod_vas smallint);
                INSERT [{name}].dbo.bed_bes VALUES
                    (90,@zone,10,'1405/01/01',0,0),
                    (2,@zone,10,'1405/02/01',0,1),
                    (3,@zone,10,'1405/03/01',1,0),
                    (4,@zone+1,10,'1405/04/01',0,0),
                    (5,@zone,11,'1405/04/01',0,1),
                    (6,@zone,11,'1405/04/01',0,4),
                    (7,@zone,11,'1405/05/01',1,1),
                    (8,@zone,12,'1405/01/01',0,1),
                    (9,@zone,12,'1405/02/01',0,0);
                """, new { zone });
            using SqlTransaction tx = db.BeginTransaction(System.Data.IsolationLevel.ReadUncommitted);
            Task<int?> State(int customer) => service.GetLatestBillCounterState(zone, customer, tx, CancellationToken.None);
            Assert.Equal(1, await State(10));
            Assert.Equal(4, await State(11));
            Assert.Equal(0, await State(12));
            Assert.Null(await State(13));
            tx.Rollback();
        }
    }
}
