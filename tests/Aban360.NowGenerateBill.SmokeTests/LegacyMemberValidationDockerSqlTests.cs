using Aban360.Api.Controllers.V1.ClaimPool.Land.Queries;
using Aban360.Common.Db.Services;
using Aban360.Common.Literals;
using Dapper;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

public sealed class LegacyMemberSqlFactAttribute : FactAttribute
{
    public LegacyMemberSqlFactAttribute()
    {
        if (string.IsNullOrEmpty(Environment.GetEnvironmentVariable("ABAN360_LEGACY_MEMBER_SQL_PASSWORD")))
            Skip = "Run Run-LegacyMemberValidation-Docker.ps1 with a disposable SQL Server.";
    }
}

public sealed class LegacyMemberValidationDockerSqlTests
{
    [LegacyMemberSqlFact]
    public async Task LegacyValidationAgainstCurrentClients()
    {
        string password = Environment.GetEnvironmentVariable("ABAN360_LEGACY_MEMBER_SQL_PASSWORD")!;
        Assert.True(int.TryParse(Environment.GetEnvironmentVariable("ABAN360_LEGACY_MEMBER_SQL_PORT"), out int port) && port is > 0 and <= 65535);
        SqlConnectionStringBuilder builder = new()
        {
            DataSource = $"tcp:127.0.0.1,{port}", InitialCatalog = "master", UserID = "sa",
            Password = password, ConnectTimeout = 3, TrustServerCertificate = true
        };
        await using SqlConnection connection = new(builder.ConnectionString);
        for (int attempt = 0; ; attempt++)
        {
            try { await connection.OpenAsync(); break; }
            catch (SqlException) when (attempt < 59) { await Task.Delay(TimeSpan.FromSeconds(2)); }
        }

        // Never reuse an existing database; this fixture is confined to the disposable container.
        await connection.ExecuteAsync("CREATE DATABASE [CustomerWarehouse]");
        await connection.ExecuteAsync("""
            CREATE TABLE CustomerWarehouse.dbo.Clients (
                BillId varchar(15) NULL, ZoneId numeric(8,0), ZoneTitle nvarchar(50),
                CustomerNumber numeric(10,0), DeletionStateId int, ToDayJalali char(10) NULL);
            INSERT CustomerWarehouse.dbo.Clients VALUES
                ('12309124',101,N'Urban',123,0,NULL),
                ('12409124',101,N'Urban',124,0,'1405/01/01'),
                ('12509124',101,N'Urban',125,0,'1405/01/01'),
                ('12509124',102,N'New zone',125,0,NULL),
                ('9500000109324',141001,N'Rural',95000001,0,NULL),
                ('12609124',101,N'Urban',126,4,NULL),
                ('00012309124',101,N'Urban',127,0,NULL),
                (NULL,101,N'Urban',128,0,NULL),
                ('',101,N'Urban',129,0,NULL);
            """);

        IConfiguration configuration = new ConfigurationBuilder().AddInMemoryCollection(
            new Dictionary<string, string?> { ["ConnectionStrings:ReportConnection"] = builder.ConnectionString }).Build();
        CommonMemberQueryService lookup = new(configuration);
        // Direct assertions ensure SQL errors cannot be hidden by the legacy 404 fallback.
        Assert.NotNull(await lookup.Get("12309124", hasException: false));
        Assert.Null(await lookup.Get("12409124", hasException: false));
        Assert.Equal(102, (await lookup.Get("12509124", hasException: false))?.ZoneId);
        Assert.NotNull(await lookup.Get("9500000109324", hasException: false));
        Assert.Null(await lookup.Get("12709124", hasException: false));

        LegacyMemberValidationController controller = new(lookup, NullLogger<LegacyMemberValidationController>.Instance)
        {
            ControllerContext = new ControllerContext { HttpContext = new DefaultHttpContext() }
        };
        controller.Request.Headers[LegacyApiKey.HeaderName] = LegacyApiKey.Value;
        foreach ((string billId, int status) in new (string, int)[]
        {
            ("12309124", 200), ("12409124", 404), ("12509124", 200),
            ("9500000109324", 200), ("12609124", 200), ("00012309124", 200),
            ("12709124", 404), ("", 404), ("   ", 404), ("abc09124", 404)
        })
        {
            ObjectResult result = Assert.IsAssignableFrom<ObjectResult>(await controller.IsValid(billId, default));
            Assert.Equal(status, result.StatusCode);
            Assert.Equal(status, Assert.IsType<LegacyMemberValidationResponse>(result.Value).ErrorCode);
        }
        controller.Request.Headers.Remove(LegacyApiKey.HeaderName);
        ObjectResult unauthorized = Assert.IsAssignableFrom<ObjectResult>(await controller.IsValid("12309124", default));
        Assert.Equal(401, unauthorized.StatusCode);
    }
}
