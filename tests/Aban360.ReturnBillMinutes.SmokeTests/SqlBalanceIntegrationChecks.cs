using Aban360.ClaimPool.Persistence.Features.Land.Commands.Implementations;
using Aban360.Common.BaseEntities;
using Aban360.Common.Exceptions;
using Aban360.OldCalcPool.Persistence.Features.Processing.Commands.Implementations;
using Dapper;
using Microsoft.Data.SqlClient;

internal static class SqlBalanceIntegrationChecks
{
    private const string ConnectionString =
        @"Server=(localdb)\Aban360MinutesReview;Database=master;Integrated Security=true;TrustServerCertificate=true;Connect Timeout=3;Pooling=false";
    private const string RegionDatabase = "Aban360BalanceReviewZone";
    private const string BillId = "1234567890123";
    private const long Opening = 5_000_000_000L;

    internal static async Task Run(Action<bool, string> check)
    {
        await using SqlConnection setup = new(ConnectionString);
        await setup.OpenAsync();
        if (await setup.ExecuteScalarAsync<int>(
            "SELECT COUNT(*) FROM sys.databases WHERE name IN ('CustomerWarehouse', 'Aban360BalanceReviewZone')") != 0)
            throw new InvalidOperationException("The dedicated review instance already contains a balance fixture database.");

        bool warehouseCreated = false;
        bool regionCreated = false;
        try
        {
            await setup.ExecuteAsync("CREATE DATABASE [CustomerWarehouse]");
            warehouseCreated = true;
            await setup.ExecuteAsync("CREATE DATABASE [Aban360BalanceReviewZone]");
            regionCreated = true;
            await setup.ExecuteAsync("""
                CREATE TABLE CustomerWarehouse.dbo.WaterDebt (BillId char(16) PRIMARY KEY, Debt bigint NOT NULL);
                CREATE TABLE Aban360BalanceReviewZone.dbo.members (
                    town int NOT NULL, radif int NOT NULL, bed_bes bigint NOT NULL,
                    n_ab int NOT NULL, n_faz int NOT NULL, G_inst_fas char(10) NOT NULL,
                    PRIMARY KEY (town, radif));
                INSERT INTO CustomerWarehouse.dbo.WaterDebt VALUES (@BillId, @Opening), ('9999999999999', 77);
                INSERT INTO Aban360BalanceReviewZone.dbo.members VALUES
                    (131302, 42, @Opening, 0, 0, '1405/01/01'),
                    (131303, 42, 77, 0, 0, '1405/01/01');
                """, new { BillId, Opening });

            const long delta = 3_000_000_000L;
            ZoneIdAndCustomerNumber customer = new(131302, 42);
            await Apply(delta, customer, commit: true);
            check(await Amounts() == (Opening + delta, Opening + delta),
                "Both SQL databases commit the full bigint amount");
            await Apply(-delta, customer, commit: true);
            check(await Amounts() == (Opening, Opening),
                "Applying the opposite SQL delta restores both original balances");

            try
            {
                await Apply(delta, new ZoneIdAndCustomerNumber(131302, 99), commit: false);
                throw new InvalidOperationException("A missing regional row must fail after the warehouse update.");
            }
            catch (InvalidCustomerCommandException)
            {
                check(await Amounts() == (Opening, Opening),
                    "Disposing the failed cross-database SQL transaction rolls back the warehouse update");
            }
            check(await setup.ExecuteScalarAsync<long>(
                "SELECT bed_bes FROM Aban360BalanceReviewZone.dbo.members WHERE town = 131303 AND radif = 42") == 77,
                "The same customer number in a different zone keeps its balance");
            check(await setup.ExecuteScalarAsync<long>(
                "SELECT Debt FROM CustomerWarehouse.dbo.WaterDebt WHERE BillId = '9999999999999'") == 77,
                "An unrelated warehouse bill keeps its balance");
        }
        finally
        {
            try
            {
                if (regionCreated) await setup.ExecuteAsync("DROP DATABASE [Aban360BalanceReviewZone]");
            }
            finally
            {
                if (warehouseCreated) await setup.ExecuteAsync("DROP DATABASE [CustomerWarehouse]");
            }
        }

        async Task Apply(long amount, ZoneIdAndCustomerNumber customer, bool commit)
        {
            await using SqlConnection connection = new(ConnectionString);
            await connection.OpenAsync();
            using SqlTransaction transaction = connection.BeginTransaction();
            await new WaterDebtCommandService(connection, transaction).UpdateAmount(BillId, amount);
            await new MembersCommandService(connection, transaction).UpdateBedbes(
                customer, amount, "1405/02/01", RegionDatabase);
            if (commit) transaction.Commit();
        }

        async Task<(long Warehouse, long Region)> Amounts()
        {
            long warehouse = await setup.ExecuteScalarAsync<long>(
                "SELECT Debt FROM CustomerWarehouse.dbo.WaterDebt WHERE BillId = @BillId", new { BillId });
            long region = await setup.ExecuteScalarAsync<long>(
                "SELECT bed_bes FROM Aban360BalanceReviewZone.dbo.members WHERE town = 131302 AND radif = 42");
            return (warehouse, region);
        }
    }
}
