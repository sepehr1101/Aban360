using Aban360.OldCalcPool.Persistence.Features.Processing.Queries.Contracts;
using Aban360.Common.Db.Extensions;
using Aban360.Common.Db.Services;
using DNTPersianUtils.Core;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

internal static class VariabOperationDockerSqlTests
{
    internal static async Task RunAsync(string database)
    {
        const int regionalZone = 101;
        const int abfarZone = 140101;
        DateTime today = DateTime.Today;
        string recentCutoff = today.AddDays(-5).ToShortPersianDateString();
        string oldCutoff = today.AddDays(-60).ToShortPersianDateString();

        await using SqlConnection connection = new(database);
        await connection.OpenAsync();
        await using (SqlCommand createRegional = new("CREATE DATABASE [101]", connection))
        {
            await createRegional.ExecuteNonQueryAsync();
        }
        await using (SqlCommand createAbfar = new("CREATE DATABASE [Abfar]", connection))
        {
            await createAbfar.ExecuteNonQueryAsync();
        }
        await using (SqlCommand seed = new("""
            CREATE TABLE [101].dbo.variab (town int NOT NULL, date_check varchar(10) NOT NULL, radif int NOT NULL, barge decimal(18, 0) NOT NULL);
            CREATE TABLE [Abfar].dbo.variab (town int NOT NULL, date_check varchar(10) NOT NULL, radif int NOT NULL, barge decimal(18, 0) NOT NULL);
            INSERT INTO [101].dbo.variab VALUES (101, @recentCutoff, 1200, 5100);
            INSERT INTO [Abfar].dbo.variab VALUES (140000, @oldCutoff, 9500000, 0), (140101, @oldCutoff, 2200, 6100), (140102, @recentCutoff, 3200, 7100);
            """, connection))
        {
            seed.Parameters.AddWithValue("@recentCutoff", recentCutoff);
            seed.Parameters.AddWithValue("@oldCutoff", oldCutoff);
            await seed.ExecuteNonQueryAsync();
        }

        ServiceCollection services = new();
        services.AddSingleton<IConfiguration>(new ConfigurationBuilder().AddInMemoryCollection(
            new Dictionary<string, string?> { ["ConnectionStrings:ReportConnection"] = database }).Build());
        services.AddCommonDbInjections();
        await using ServiceProvider provider = services.BuildServiceProvider(validateScopes: true);
        await using AsyncServiceScope scope = provider.CreateAsyncScope();
        IVariabOperationValidationService service = scope.ServiceProvider.GetRequiredService<IVariabOperationValidationService>();

        Program.Check(!await service.IsOperationValid(regionalZone, today.AddDays(-6).ToShortPersianDateString()),
            "Variab allowed a date before the regional cutoff.");
        Program.Check(!await service.IsOperationValid(regionalZone, recentCutoff),
            "Variab allowed a date equal to the regional cutoff.");
        Program.Check(await service.IsOperationValid(regionalZone, today.AddDays(-4).ToShortPersianDateString()),
            "Variab rejected a date after the regional cutoff.");
        Program.Check(!await service.IsOperationValid(abfarZone, today.AddDays(-41).ToShortPersianDateString()),
            "Variab allowed a date older than 40 days.");
        Program.Check(!await service.IsOperationValid(abfarZone, today.AddDays(-40).ToShortPersianDateString()),
            "Variab allowed a date exactly 40 days old.");
        Program.Check(await service.IsOperationValid(abfarZone, today.AddDays(-39).ToShortPersianDateString()),
            "Variab rejected a date 39 days old in a different Persian month.");
        await Xunit.Assert.ThrowsAsync<InvalidOperationException>(() =>
            service.IsOperationValid(140103, today.ToShortPersianDateString()));

        IVariabService numbers = scope.ServiceProvider.GetRequiredService<IVariabService>();
        Xunit.Assert.Equal(1200, await numbers.GetAndRenewRadif(regionalZone));
        Xunit.Assert.Equal(1201, await numbers.GetAndRenewRadif(regionalZone));
        Xunit.Assert.Equal(9500000, await numbers.GetAndRenewRadif(abfarZone));
        Xunit.Assert.Equal(9500001, await numbers.GetAndRenewRadif(140102));
        using (SqlTransaction transaction = connection.BeginTransaction(System.Data.IsolationLevel.Serializable))
        {
            Xunit.Assert.Equal(1202, await numbers.GetAndRenewRadif(regionalZone, connection, transaction, CancellationToken.None));
            transaction.Rollback();
        }
        Xunit.Assert.Equal(1202, await numbers.GetAndRenewRadif(regionalZone));
        int[] parallel = await Task.WhenAll(numbers.GetAndRenewRadif(regionalZone), numbers.GetAndRenewRadif(regionalZone));
        Xunit.Assert.Equal(new[] { 1203, 1204 }, parallel.OrderBy(n => n).ToArray());
        await using (SqlCommand verify = new("SELECT radif FROM [Abfar].dbo.variab WHERE town=140000", connection))
            Xunit.Assert.Equal(9500002, (int)(await verify.ExecuteScalarAsync())!);
        await using (SqlCommand verify = new("SELECT radif FROM [Abfar].dbo.variab WHERE town=140101", connection))
            Xunit.Assert.Equal(2200, (int)(await verify.ExecuteScalarAsync())!);
        await using (SqlCommand verify = new("SELECT radif FROM [101].dbo.variab WHERE town=101", connection))
            Xunit.Assert.Equal(1205, (int)(await verify.ExecuteScalarAsync())!);
        Xunit.Assert.Equal(new decimal[] { 5100, 5101, 5102 }, await numbers.GetAndRenew(regionalZone, 3));
        Xunit.Assert.Equal(new decimal[] { 5103 }, await numbers.GetAndRenew(regionalZone, 1));
        Xunit.Assert.Equal(new decimal[] { 6100, 6101 }, await numbers.GetAndRenew(abfarZone, 2));
        Xunit.Assert.Equal(new decimal[] { 7100 }, await numbers.GetAndRenew(140102, 1));

        Console.WriteLine("PASS: Variab operation validation on regional and Abfar SQL Server databases.");
    }
}
