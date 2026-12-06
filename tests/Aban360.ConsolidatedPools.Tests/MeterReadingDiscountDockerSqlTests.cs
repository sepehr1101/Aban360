using Aban360.CalculationPool.Domain.Features.MeterReading.Dtos.Commands;
using Aban360.CalculationPool.Persistence.Features.MeterReading.Commands.Implementations;
using Dapper;
using Microsoft.Data.SqlClient;
using Xunit;

internal static class MeterReadingDiscountDockerSqlTests
{
    internal static async Task RunAsync(string database)
    {
        await using SqlConnection connection = new(database);
        await connection.OpenAsync();
        await using SqlTransaction transaction = (SqlTransaction)await connection.BeginTransactionAsync();
        await connection.ExecuteAsync("""
            CREATE TABLE Atlas.dbo.MeterReadingDetail
            (
                Id int NOT NULL PRIMARY KEY,
                SumItems float NULL,
                SumItemsBeforeDiscount float NULL,
                DiscountSum float NULL,
                Consumption float NULL,
                MonthlyConsumption float NULL,
                AbBahaDiscount decimal(18, 2) NULL,
                HotSeasonDiscount decimal(18, 2) NULL,
                HotSeasonFazelabDiscount decimal(18, 2) NULL,
                FazelabDiscount decimal(18, 2) NULL,
                AbonmanAbDiscount decimal(18, 2) NULL,
                AbonmanFazelabDiscount decimal(18, 2) NULL,
                AvarezDiscount decimal(18, 2) NULL,
                JavaniDiscount decimal(18, 2) NULL,
                BoodjeDiscount decimal(18, 2) NULL,
                MaliatDiscount decimal(18, 2) NULL
            );
            INSERT INTO Atlas.dbo.MeterReadingDetail (Id, AbBahaDiscount, HotSeasonFazelabDiscount)
            VALUES (1, 900, 900), (2, 900, 900);
            """, transaction: transaction);

        MeterReadingWithAbBahaResultUpdateDto discounted = new(1, 1000, 1055, 55, 90, 30)
        {
            AbBahaDiscount = 1, HotSeasonDiscount = 2, HotSeasonFazelabDiscount = 3, FazelabDiscount = 4,
            AbonmanAbDiscount = 5, AbonmanFazelabDiscount = 6, AvarezDiscount = 7, JavaniDiscount = 8,
            BoodjeDiscount = 9, MaliatDiscount = 10,
        };
        MeterReadingDetailCommandService command = new(connection, transaction);
        await command.Update([discounted, new MeterReadingWithAbBahaResultUpdateDto(2, 0, 0, 0, 0, 0)]);

        decimal[] amounts = (await connection.QueryAsync<decimal>("""
            SELECT d.Amount
            FROM Atlas.dbo.MeterReadingDetail m
            CROSS APPLY (VALUES
                (1, m.AbBahaDiscount), (2, m.HotSeasonDiscount), (3, m.HotSeasonFazelabDiscount),
                (4, m.FazelabDiscount), (5, m.AbonmanAbDiscount), (6, m.AbonmanFazelabDiscount),
                (7, m.AvarezDiscount), (8, m.JavaniDiscount), (9, m.BoodjeDiscount), (10, m.MaliatDiscount)
            ) d(Item, Amount)
            ORDER BY m.Id, d.Item;
            """, transaction: transaction)).ToArray();
        Assert.Equal(Enumerable.Range(1, 10).Select(item => (decimal)item).Concat(new decimal[10]), amounts);

        double[] financialValues = (await connection.QueryAsync<double>("""
            SELECT d.Amount
            FROM Atlas.dbo.MeterReadingDetail m
            CROSS APPLY (VALUES (1, m.SumItems), (2, m.SumItemsBeforeDiscount), (3, m.DiscountSum),
                (4, m.Consumption), (5, m.MonthlyConsumption)) d(Item, Amount)
            ORDER BY m.Id, d.Item;
            """, transaction: transaction)).ToArray();
        Assert.Equal(new double[] { 1000, 1055, 55, 90, 30, 0, 0, 0, 0, 0 }, financialValues);
        await transaction.RollbackAsync();
    }
}
