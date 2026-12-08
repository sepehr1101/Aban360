using Aban360.OldCalcPool.Domain.Features.Processing.Dto.Commands;
using Dapper;
using Microsoft.Data.SqlClient;

namespace Aban360.OldCalcPool.Persistence.Features.Processing.Queries.Implementations;

internal sealed partial class DiscountRepairStore
{
    private const string WarehouseBillKey = """
        w.ZoneId = @ZoneId AND w.CustomerNumber = @CustomerNumber AND w.BillId = @BillId
        AND w.PayId = @PaymentId AND w.RegisterDay = @RegisterDate AND w.TypeCode = 1 AND ISNULL(w.OldDbDel, 0) = 0
        """;

    private static readonly string[] WarehouseColumns = Enumerable.Range(1, 18).Select(number => $"ItemOff{number}").ToArray();
    private static readonly string WarehouseProjection = string.Join(", ", WarehouseColumns.Select(column => $"w.{column}"));
    private static readonly string BackupProjection = string.Join(", ", WarehouseColumns.Select(column => $"s.{column}"));
    private static readonly string ExpectedProjection = string.Join(", ", WarehouseColumns.Select(column => $"@{column}"));

    private static string FindWarehouseBillSql => $"""
        DECLARE @billRowId bigint;
        SELECT @billRowId = CASE WHEN COUNT_BIG(*) = 1 THEN MAX(w.Id) END
        FROM CustomerWarehouse.dbo.Bills w WITH (UPDLOCK, HOLDLOCK)
        WHERE {WarehouseBillKey};
        """;

    internal static Task<bool> WriteWarehouseAmounts(SqlConnection connection, DiscountRepairItem item, decimal billedAmount,
        DiscountRepairAmounts amounts, SqlTransaction transaction, CancellationToken token)
    {
        string columnList = string.Join(", ", WarehouseColumns);
        string compatibleDiscount = string.Join(" AND ", WarehouseColumns.Select(column => $"ISNULL(w.{column}, 0) IN (0, @{column})"));
        string update = string.Join(", ", WarehouseColumns.Select(column => $"{column} = @{column}"));
        string sql = $"""
            {FindWarehouseBillSql}

            INSERT Atlas.dbo.DiscountRepairWarehouseBackup (ItemId, WarehouseBillId, SumItems, {columnList})
            SELECT @Id, w.Id, w.SumItems, {WarehouseProjection}
            FROM CustomerWarehouse.dbo.Bills w
            WHERE w.Id = @billRowId AND w.SumItems = @billedAmount
              AND {compatibleDiscount};
            IF @@ROWCOUNT <> 1
            BEGIN
                SELECT CONVERT(bit, 0);
                RETURN;
            END;

            UPDATE w SET {update}
            FROM CustomerWarehouse.dbo.Bills w
            WHERE w.Id = @billRowId;
            DECLARE @affected int = @@ROWCOUNT;

            SELECT CONVERT(bit, CASE WHEN @affected = 1 AND EXISTS (
                SELECT 1 FROM CustomerWarehouse.dbo.Bills w
                WHERE w.Id = @billRowId AND {WarehouseBillKey} AND w.SumItems = @billedAmount
                  AND NOT EXISTS (SELECT {WarehouseProjection} EXCEPT SELECT {ExpectedProjection})
            ) THEN 1 ELSE 0 END);
            """;

        DynamicParameters parameters = WarehouseParameters(item, amounts);
        parameters.Add("billedAmount", billedAmount);
        return connection.ExecuteScalarAsync<bool>(new CommandDefinition(sql, parameters, transaction, cancellationToken: token));
    }

    internal static Task<bool> RestoreWarehouseAmounts(SqlConnection connection, DiscountRepairItem item, DiscountRepairAmounts amounts,
        SqlTransaction transaction, CancellationToken token)
    {
        string update = string.Join(", ", WarehouseColumns.Select(column => $"{column} = s.{column}"));
        string sql = $"""
            IF NOT EXISTS (SELECT 1 FROM Atlas.dbo.DiscountRepairWarehouseBackup WHERE ItemId = @Id)
            BEGIN
                SELECT CONVERT(bit, 1);
                RETURN;
            END;

            {FindWarehouseBillSql}

            UPDATE w SET {update}
            FROM CustomerWarehouse.dbo.Bills w
            JOIN Atlas.dbo.DiscountRepairWarehouseBackup s ON s.ItemId = @Id AND s.WarehouseBillId = w.Id
            WHERE w.Id = @billRowId AND w.SumItems = s.SumItems
              AND NOT EXISTS (SELECT {WarehouseProjection} EXCEPT SELECT {ExpectedProjection});
            DECLARE @affected int = @@ROWCOUNT;

            SELECT CONVERT(bit, CASE WHEN @affected = 1 AND EXISTS (
                SELECT 1 FROM CustomerWarehouse.dbo.Bills w
                JOIN Atlas.dbo.DiscountRepairWarehouseBackup s ON s.ItemId = @Id AND s.WarehouseBillId = w.Id
                WHERE w.Id = @billRowId AND {WarehouseBillKey} AND w.SumItems = s.SumItems
                  AND NOT EXISTS (SELECT {WarehouseProjection} EXCEPT SELECT {BackupProjection})
            ) THEN 1 ELSE 0 END);
            """;
        return connection.ExecuteScalarAsync<bool>(new CommandDefinition(sql, WarehouseParameters(item, amounts), transaction,
            cancellationToken: token));
    }

    internal static decimal[] GetWarehouseDiscountItems(DiscountRepairAmounts amounts) =>
    [
        amounts.AbBaha, amounts.FasBaha, amounts.AbonAb, amounts.AbonFas, amounts.Shahrdari, 0, 0, 0, 0,
        amounts.Javani, amounts.ZaribFasl, 0, 0, 0, 0, amounts.Bodjeh, 0, amounts.Avarez,
    ];

    private static DynamicParameters WarehouseParameters(DiscountRepairItem item, DiscountRepairAmounts amounts)
    {
        DynamicParameters parameters = new(new
        {
            item.Id, item.ZoneId, item.CustomerNumber, item.BillId, item.PaymentId, item.RegisterDate,
        });
        decimal[] discounts = GetWarehouseDiscountItems(amounts);
        for (int index = 0; index < WarehouseColumns.Length; index++)
        {
            parameters.Add(WarehouseColumns[index], discounts[index]);
        }
        return parameters;
    }
}
