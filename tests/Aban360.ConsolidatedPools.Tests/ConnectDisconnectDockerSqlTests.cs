using Aban360.Common.BaseEntities;
using Aban360.ReportPool.Application.Extensions;
using Aban360.ReportPool.Application.Features.BuiltsIns.PaymentTransacionts.Handlers.Contracts;
using Aban360.ReportPool.Domain.Features.BuiltIns.PaymentsTransactions.Inputs;
using Aban360.ReportPool.Domain.Features.BuiltIns.PaymentsTransactions.Outputs;
using Aban360.ReportPool.Persistence.Extentions;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

internal static class ConnectDisconnectDockerSqlTests
{
    private const string FromDate = "1404/01/02";
    private const string ToDate = "1404/01/03";

    internal static async Task RunAsync(string database)
    {
        await SeedWarehouseAsync(database);

        ServiceCollection services = new();
        services.AddSingleton<IConfiguration>(new ConfigurationBuilder().AddInMemoryCollection(
            new Dictionary<string, string?> { ["ConnectionStrings:ReportConnection"] = database }).Build());
        services.AddReportPoolApplicationInjections();
        services.AddReportPoolPersistenceInjections();
        await using ServiceProvider provider = services.BuildServiceProvider(validateScopes: true);
        await using AsyncServiceScope scope = provider.CreateAsyncScope();
        await CheckReportsAsync(scope.ServiceProvider, isRegisterDate: true);
        await CheckReportsAsync(scope.ServiceProvider, isRegisterDate: false);

        Console.WriteLine("PASS: five ConnectDisconnect reports on Docker SQL Server, by registration and result dates.");
    }

    private static async Task CheckReportsAsync(IServiceProvider services, bool isRegisterDate)
    {
        string mode = isRegisterDate ? "registration date" : "result date";
        int northDisconnects = isRegisterDate ? 3 : 2;
        int firstCompanyDisconnects = isRegisterDate ? 2 : 1;
        string? reconnectResult = isRegisterDate ? null : "Done";
        ConnectDisconnectMainInputDto mainInput = new()
        {
            ZoneIds = [101, 102], FromDateJalali = FromDate, ToDateJalali = ToDate, IsRegisterDate = isRegisterDate
        };
        ConnectDisconnectDetailInputDto detailInput = new()
        {
            ZoneId = 101, FromDateJalali = FromDate, ToDateJalali = ToDate, IsRegisterDate = isRegisterDate
        };
        ConnectDisconnectVeryDetailInputDto veryDetailInput = new()
        {
            ZoneId = 101, FromDateJalali = FromDate, ToDateJalali = ToDate, IsRegisterDate = isRegisterDate
        };

        ReportOutput<ConnectDisconnectMainHeaderOutputDto, ConnectDisconnectMainDataOutputDto> main =
            await services.GetRequiredService<IConnectDisconnectMainHandler>().Handle(mainInput, CancellationToken.None);
        Program.Check(main.ReportData.Select(row => (row.ZoneTitle, row.TypeTitle, row.Count)).SequenceEqual(
            [("North", "Disconnect", northDisconnects), ("North", "Reconnect", 1), ("South", "Disconnect", 1)]),
            $"ConnectDisconnect main rows differ by {mode}.");
        Program.Check(main.ReportHeader is { ZoneCount: 2, RecordCount: 3 } &&
            main.ReportHeader.CustomerCount == northDisconnects + 2, $"ConnectDisconnect main totals differ by {mode}.");

        ReportOutput<ConnectDisconnectMainHeaderOutputDto, ConnectDisconnectMainByCompanyDataOutputDto> mainByCompany =
            await services.GetRequiredService<IConnectDisconnectMainWithCompanyHandler>().Handle(mainInput, CancellationToken.None);
        Program.Check(mainByCompany.ReportData.Select(row => (row.ZoneTitle, row.CompanyTitle, row.TypeTitle, row.Count)).SequenceEqual(
            [("North", "Alpha", "Disconnect", firstCompanyDisconnects), ("North", "Beta", "Disconnect", 1),
             ("North", "Beta", "Reconnect", 1), ("South", "Alpha", "Disconnect", 1)]),
            $"ConnectDisconnect main by company rows differ by {mode}.");
        Program.Check(mainByCompany.ReportHeader is { ZoneCount: 2, RecordCount: 4 } &&
            mainByCompany.ReportHeader.CustomerCount == northDisconnects + 2,
            $"ConnectDisconnect main by company totals differ by {mode}.");

        ReportOutput<ConnectDisconnectDetailHeaderOutputDto, ConnectDisconnectDetailDataOutputDto> detail =
            await services.GetRequiredService<IConnectDisconnectDetailHandler>().Handle(detailInput, CancellationToken.None);
        Program.Check(detail.ReportData.Select(row => (row.ZoneTitle, row.TypeTitle, row.CommandCauseTitle, (string?)row.ResultTitle, row.Count))
            .SequenceEqual([("North", "Disconnect", "Debt", "Done", northDisconnects), ("North", "Reconnect", "Review", reconnectResult, 1)]),
            $"ConnectDisconnect detail rows differ by {mode}.");
        Program.Check(detail.ReportHeader.RecordCount == 2 && detail.ReportHeader.CustomerCount == northDisconnects + 1,
            $"ConnectDisconnect detail totals differ by {mode}.");

        ReportOutput<ConnectDisconnectDetailHeaderOutputDto, ConnectDisconnectDetailByCompanyDataOutputDto> detailByCompany =
            await services.GetRequiredService<IConnectDisconnectDetailWithCompanyHandler>().Handle(detailInput, CancellationToken.None);
        Program.Check(detailByCompany.ReportData.Select(row =>
                (row.ZoneTitle, row.CompanyTitle, row.TypeTitle, row.CommandCauseTitle, (string?)row.ResultTitle, row.Count))
            .SequenceEqual([("North", "Alpha", "Disconnect", "Debt", "Done", firstCompanyDisconnects),
                ("North", "Beta", "Disconnect", "Debt", "Done", 1), ("North", "Beta", "Reconnect", "Review", reconnectResult, 1)]),
            $"ConnectDisconnect detail by company rows differ by {mode}.");
        Program.Check(detailByCompany.ReportHeader.RecordCount == 3 && detailByCompany.ReportHeader.CustomerCount == northDisconnects + 1,
            $"ConnectDisconnect detail by company totals differ by {mode}.");

        ReportOutput<ConnectDisconnectVeryDetailHeaderOutputDto, ConnectDisconnectVeryDetailDataOutputDto> veryDetail =
            await services.GetRequiredService<IConnectDisconnectVeryDetailHandler>().Handle(veryDetailInput, CancellationToken.None);
        ConnectDisconnectVeryDetailDataOutputDto[] rows = veryDetail.ReportData.OrderBy(row => row.Id).ToArray();
        long[] expectedIds = isRegisterDate ? [1, 2, 3, 4] : [1, 3, 5];
        Program.Check(rows.Select(row => row.Id).SequenceEqual(expectedIds) && rows.All(row => row.ZoneId == 101),
            $"ConnectDisconnect very detail selected incorrect requests by {mode}.");
        Program.Check(rows[0] is { BillId: "1001", WaterDebt: 9000000000, CompanyTitle: "Alpha", ResultId: 7 } &&
            rows[0].CommandDateTime == new DateTime(2025, 3, 22, 8, 0, 0) &&
            rows[0].ResultDateTime == new DateTime(2025, 3, 23, 16, 0, 0) && rows[^1].ResultTitle == reconnectResult,
            $"ConnectDisconnect very detail mapped incorrect values by {mode}.");
        Program.Check(veryDetail.ReportHeader.RecordCount == expectedIds.Length &&
            veryDetail.ReportHeader.CustomerCount == expectedIds.Length, $"ConnectDisconnect very detail totals differ by {mode}.");
    }

    private static async Task SeedWarehouseAsync(string database)
    {
        const string fixture = """
            CREATE TABLE [CustomerWarehouse].[dbo].[ConnectDisconnect] (
                Id bigint NOT NULL PRIMARY KEY,
                BillId char(12) NOT NULL,
                ZoneId int NOT NULL,
                ZoneTitle nvarchar(32) NOT NULL,
                WaterDebt bigint NOT NULL DEFAULT 0,
                CommandDateTime datetime2 NOT NULL,
                CommandBy uniqueidentifier NOT NULL DEFAULT NEWID(),
                CommandCauseId int NOT NULL DEFAULT 1,
                CommandCauseTitle nvarchar(32) NOT NULL,
                ResultDateTime datetime2 NULL,
                ResultBy uniqueidentifier NULL,
                ResultId int NULL,
                ResultTitle nvarchar(32) NULL,
                CompanyId int NULL,
                CompanyTitle nvarchar(32) NULL,
                PersonnelId uniqueidentifier NULL,
                PersonnelName nvarchar(32) NULL,
                TypeId int NOT NULL,
                TypeTitle nvarchar(32) NOT NULL,
                JudicialNoticeId nvarchar(32) NULL,
                RemovedBy uniqueidentifier NULL,
                RemovedDateTime datetime2 NULL
            );

            INSERT INTO [CustomerWarehouse].[dbo].[ConnectDisconnect]
                (Id, BillId, ZoneId, ZoneTitle, WaterDebt, CommandDateTime, CommandCauseTitle,
                 ResultDateTime, ResultId, ResultTitle, CompanyTitle, TypeId, TypeTitle)
            VALUES
                (1, ' 1001 ', 101, 'North', 9000000000, '2025-03-22T08:00:00', 'Debt',   '2025-03-23T16:00:00', 7,    'Done', 'Alpha', 1, 'Disconnect'),
                (2, '1002',   101, 'North', 0,          '2025-03-23T09:00:00', 'Debt',   '2025-03-24T16:00:00', 7,    'Done', 'Alpha', 1, 'Disconnect'),
                (3, '1003',   101, 'North', 0,          '2025-03-22T10:00:00', 'Debt',   '2025-03-23T17:00:00', 7,    'Done', 'Beta',  1, 'Disconnect'),
                (4, '1004',   101, 'North', 0,          '2025-03-23T11:00:00', 'Review', NULL,                  NULL, NULL,   'Beta',  2, 'Reconnect'),
                (5, '1005',   101, 'North', 0,          '2025-03-21T11:00:00', 'Review', '2025-03-22T16:00:00', 7,    'Done', 'Beta',  2, 'Reconnect'),
                (6, '1006',   102, 'South', 0,          '2025-03-22T08:00:00', 'Debt',   '2025-03-23T16:00:00', 7,    'Done', 'Alpha', 1, 'Disconnect'),
                (7, '1007',   103, 'West',  0,          '2025-03-22T08:00:00', 'Debt',   '2025-03-23T16:00:00', 7,    'Done', 'Alpha', 1, 'Disconnect'),
                (8, '1008',   101, 'North', 0,          '2025-03-24T08:00:00', 'Debt',   '2025-03-24T16:00:00', 7,    'Done', 'Alpha', 1, 'Disconnect');
            """;

        await using SqlConnection connection = new(database);
        await connection.OpenAsync();
        await using SqlCommand command = new(fixture, connection);
        await command.ExecuteNonQueryAsync();
    }
}
