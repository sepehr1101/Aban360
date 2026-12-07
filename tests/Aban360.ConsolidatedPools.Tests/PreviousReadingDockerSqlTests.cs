using Aban360.Common.BaseEntities;
using Aban360.Common.Db.Extensions;
using Aban360.Common.Db.Services;
using Aban360.Common.Db.Services.Dtos;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

internal static class PreviousReadingDockerSqlTests
{
    internal static async Task RunAsync(string database)
    {
        await using SqlConnection connection = new(database);
        await connection.OpenAsync();
        await using (SqlCommand create = new("CREATE DATABASE [Db70]", connection))
        {
            await create.ExecuteNonQueryAsync();
        }

        await using (SqlCommand rules = new("""
            CREATE TABLE [Db70].dbo.BillReturnCause (Id int, RemoveDateTime datetime NULL, IsLastMeterValid bit);
            CREATE TABLE [Db70].dbo.CounterVaziat (MoshtarakinId int, Title nvarchar(30));
            INSERT INTO [Db70].dbo.BillReturnCause VALUES (10, NULL, 1), (11, NULL, 0), (12, '2026-01-01', 1);
            INSERT INTO [Db70].dbo.CounterVaziat VALUES (0, N'Normal'), (4, N'Closed'), (7, N'Barrier'), (8, N'Invalid');
            """, connection))
        {
            await rules.ExecuteNonQueryAsync();
        }

        foreach (string databaseName in new[] { "101", "Abfar" })
        {
            await using SqlCommand tables = new($"""
                CREATE TABLE [{databaseName}].dbo.bed_bes (
                    id int, town int, radif int, date_bed varchar(10), pri_date varchar(10), today_date varchar(10),
                    pri_no int, today_no int, del int, cod_vas int, rate real, masraf int);
                CREATE TABLE [{databaseName}].dbo.REPAIR (town int, radif int, pri_date varchar(10), today_date varchar(10), elat int);
                CREATE TABLE [{databaseName}].dbo.members (town int, radif int, inst_ab varchar(10));
                """, connection);
            await tables.ExecuteNonQueryAsync();
        }

        await using (SqlCommand seed = new("""
            INSERT INTO [101].dbo.members VALUES (101, 1, '1401/01/01'), (101, 2, '1401/01/02'), (101, 3, '1401/01/03');
            INSERT INTO [101].dbo.bed_bes VALUES
                (1, 101, 1, '1405/02/01', '1405/01/01', '1405/01/30', 100, 110, 0, 0, 1, 10),
                (2, 101, 1, '1405/02/01', '1405/01/01', '1405/01/31', 100, 120, 0, 0, 2, 20),
                (3, 101, 1, '1405/03/01', '1405/02/01', '1405/02/29', 120, 0, 0, 4, 0, 0),
                (4, 101, 1, '1405/03/02', '1405/02/01', '1405/02/30', 120, 900, 0, 7, 0, 0),
                (5, 101, 1, '1405/03/03', '1405/02/01', '1405/02/31', 120, 901, 0, 8, 0, 0),
                (6, 101, 1, '1405/03/04', '1405/02/01', '1405/02/31', 120, 902, 0, 99, 0, 0),
                (7, 101, 1, '1405/03/10', '1405/03/01', '1405/03/09', 120, 903, 1, 0, 0, 0),
                (8, 101, 1, '1405/04/10', '1405/04/01', '1405/04/09', 120, 904, 1, 0, 0, 0),
                (9, 101, 3, '1405/02/01', '1405/01/01', '1405/01/31', 100, 130, 1, 0, 3, 30),
                (10, 101, 4, '1405/02/01', '1405/01/01', '1405/01/31', 100, 140, 1, 0, 4, 40),
                (11, 101, 1, '1405/01/31', '1405/01/01', '1405/01/29', 100, 905, 0, 0, 1, 10),
                (12, 101, 2, '1405/02/01', '1405/01/01', '1405/01/31', 100, 906, 0, 4, 0, 0);
            INSERT INTO [101].dbo.REPAIR VALUES
                (101, 1, '1405/03/01', '1405/03/09', 10),
                (101, 3, '1405/01/01', '1405/01/31', 11),
                (101, 4, '1405/01/01', '1405/01/31', 12);
            INSERT INTO [Abfar].dbo.members VALUES (140101, 1, '1401/01/01'), (140102, 1, '1402/01/01');
            INSERT INTO [Abfar].dbo.bed_bes VALUES
                (1, 140101, 1, '1405/02/01', '1405/01/01', '1405/01/31', 100, 510, 0, 0, 1, 10),
                (2, 140102, 1, '1405/03/01', '1405/02/01', '1405/02/31', 200, 990, 0, 0, 2, 20);
            """, connection))
        {
            await seed.ExecuteNonQueryAsync();
        }

        ServiceCollection services = new();
        services.AddSingleton<IConfiguration>(new ConfigurationBuilder().AddInMemoryCollection(
            new Dictionary<string, string?> { ["ConnectionStrings:ReportConnection"] = database }).Build());
        services.AddCommonDbInjections();
        using ServiceProvider provider = services.BuildServiceProvider();
        IPreviousMeterReadingQueryService service = provider.GetRequiredService<IPreviousMeterReadingQueryService>();

        await CheckReading(101, 1, 120, "1405/01/31");
        await CheckReading(101, 2, 0, "1401/01/02");
        await CheckReading(101, 3, 130, "1405/01/31");
        await CheckReading(101, 4, 140, "1405/01/31");
        await CheckReading(140101, 1, 510, "1405/01/31");
        await CheckReading(140102, 1, 990, "1405/02/31");
        Assert.Null(await service.GetPreviousDateAndNumber(new(101, 999)));

        async Task CheckReading(int zone, int customer, int number, string date)
        {
            PreviousMeterReadingDto result = Assert.IsType<PreviousMeterReadingDto>(
                await service.GetPreviousDateAndNumber(new ZoneIdAndCustomerNumber(zone, customer)));
            Assert.Equal(number, result.PreviousNumber);
            Assert.Equal(date, result.PreviousDateJalali);
        }
    }
}
