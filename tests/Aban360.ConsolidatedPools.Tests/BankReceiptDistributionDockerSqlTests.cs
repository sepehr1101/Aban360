using Aban360.Common.Extensions;
using Aban360.PaymentPool.Application.Features.BankReceipt.Contracts;
using Aban360.PaymentPool.Domain.Features.BankReceipt.Dto;
using Aban360.PaymentPool.Domain.Features.BankReceipt.Entities;
using Aban360.PaymentPool.Persistence.Features.BankReceipt.Contracts;
using Dapper;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

internal static class BankReceiptDistributionDockerSqlTests
{
    internal static async Task RunAsync(string database, IServiceProvider services, Guid userId)
    {
        await using SqlConnection connection = new(database);
        await connection.OpenAsync();
        await connection.ExecuteAsync("CREATE DATABASE [139999]");
        await connection.ExecuteAsync("CREATE DATABASE [Db70]");
        try
        {
            string billId = TransactionIdGenerator.GenerateBillId("123456", "091");
            await connection.ExecuteAsync("""
                CREATE TABLE [Db70].dbo.T52 (C1 int, C3 int, C9 bigint, C10 bigint);
                INSERT [Db70].dbo.T52 VALUES (139999,91,1,999999);
                CREATE TABLE [CustomerWarehouse].dbo.Clients
                    (BillId nvarchar(13), ZoneId int, CustomerNumber bigint, ToDayJalali varchar(10) NULL);
                INSERT [CustomerWarehouse].dbo.Clients VALUES (@billId,139999,123456,NULL);
                CREATE TABLE [139999].dbo.members (
                    town int, radif bigint, bill_id nvarchar(13), cod_enshab int,
                    enshab decimal(8,2), tedad_mas int, tedad_tej int, tedad_vahd int, bed_bes bigint NULL);
                INSERT [139999].dbo.members VALUES (139999,123456,@billId,1,1,2,0,0,1000000);
                CREATE TABLE [139999].dbo.vosolab (
                    id int IDENTITY PRIMARY KEY, town int, radif bigint, sh_ghabs nvarchar(13),
                    sh_pard nvarchar(13), pard bigint, cod_bank nvarchar(10), type_pay nvarchar(2),
                    pay_date varchar(10), date_bank varchar(10), date_bes varchar(10), date_sabt varchar(10), cod_enshab int);
                CREATE TABLE [139999].dbo.vosolEN (
                    id int IDENTITY PRIMARY KEY, town int, radif bigint, par_no varchar(20), pay_date varchar(10),
                    date_bes varchar(10), date_bank varchar(10), date_sabt varchar(10), cod_bank varchar(10),
                    serial int, ser smallint, cod1 bigint, cod2 bigint, cod3 bigint, pard bigint, jam bigint,
                    elat int, barge int, enshab decimal(8,2), cod_enshab int, operator smallint, type_pay varchar(2),
                    sh_pard varchar(13), sh_ghabs varchar(13), type int, noe_bed int, mohlat varchar(10),
                    tedad_mas int, tedad_tej int, tedad_vahd int, CHECK_NO varchar(20), cod_report varchar(20),
                    CHK_KARBARI int, Pass_check int, C120 bigint, C220 bigint, tmp_date_bes varchar(10),
                    tmp_date_sabt varchar(10), tmp_pay_date varchar(10), tmp_date_bank varchar(10));
                """, new { billId });

            short bankId = await connection.QuerySingleAsync<short>("SELECT Id FROM Atlas.PaymentPool.Bank WHERE CentralBankCode='14'");
            BankReceiptImport import = new()
            {
                Id = Guid.NewGuid(), UserId = userId, Username = "tester", BankId = bankId,
                BankName = "Test", FileName = "distribution-test.091", FileHash = new string('d', 64),
                CreatedAt = DateTime.UtcNow, Status = BankReceiptImportStatus.Reconciled,
                Header = new() { BankCode = "14", RecordCount = 4, Amount = 16000 }, DataRowCount = 4
            };
            import.Rows.AddRange([
                Row(2, 1000, "100"), Row(3, 2000, "101"), Row(4, 4000, "000"), Row(5, 9000, "500")
            ]);
            BankReceiptRow Row(int line, long amount, string type) => new()
            {
                LineNumber = line, BillId = billId, PaymentId = TransactionIdGenerator.GeneratePaymentId(amount, billId, type),
                Amount = amount, BankCode = "14", ChannelType = 59, PayDate = "14050901", BranchCode = "000123", ReferenceCode = "123456",
                Hash = line.ToString().PadLeft(64, '0'), IsMatched = true
            };
            IBankReceiptImportRepository repository = services.GetRequiredService<IBankReceiptImportRepository>();
            IBankReceiptReconciliationService reconciliation = services.GetRequiredService<IBankReceiptReconciliationService>();
            IReadOnlyDictionary<int, BankReceiptMatch> matches = await reconciliation.Reconcile(import.Rows, CancellationToken.None);
            Assert.All(matches.Values, match => { Assert.Empty(match.Issues); Assert.Null(match.InvoiceId); });
            // Reconciliation uses current BillId only, even without a matching zone/city in T52.
            string activeUnmapped = TransactionIdGenerator.GenerateBillId("987651", "092");
            string historicalOnly = TransactionIdGenerator.GenerateBillId("987652", "091");
            string unknownOutside = TransactionIdGenerator.GenerateBillId("987653", "092");
            await connection.ExecuteAsync("""
                INSERT CustomerWarehouse.dbo.Clients (BillId, ZoneId, CustomerNumber, ToDayJalali)
                VALUES (@activeUnmapped, 999999, 987651, NULL), (@historicalOnly, 139999, 987652, '1405/08/01');
                """, new { activeUnmapped, historicalOnly });
            IReadOnlyDictionary<int, BankReceiptMatch> simplified = await reconciliation.Reconcile([
                new BankReceiptRow { LineNumber = 10, BillId = activeUnmapped },
                new BankReceiptRow { LineNumber = 11, BillId = historicalOnly },
                new BankReceiptRow { LineNumber = 12, BillId = unknownOutside }
            ], CancellationToken.None);
            Assert.Empty(simplified[10].Issues);
            Assert.Equal("UnknownBillId", Assert.Single(simplified[11].Issues).Code);
            Assert.Equal("OutsideIsfahan", Assert.Single(simplified[12].Issues).Code);

            await repository.Create(import, CancellationToken.None);
            BankReceiptImport renamed = new() { Id = Guid.NewGuid(), UserId = userId, BankId = bankId,
                FileName = "renamed.091", FileHash = import.FileHash, CreatedAt = DateTime.UtcNow };
            await Assert.ThrowsAsync<Aban360.Common.Exceptions.BaseException>(() => repository.Create(renamed, CancellationToken.None));
            int uploaderId = await repository.Commit(import, 0, CancellationToken.None);
            Assert.Equal(4, await connection.ExecuteScalarAsync<int>("SELECT COUNT(*) FROM Atlas.PaymentPool.Credit WHERE UploaderId=@uploaderId AND InvoiceId IS NULL AND InvoiceInstallmentId IS NULL", new { uploaderId }));
            BankReceiptRow sameEvent = Row(2, 1000, "100");
            Assert.Contains(sameEvent.Hash, await repository.FindCommittedPayments([sameEvent], CancellationToken.None));
            sameEvent.Hash = new string('e', 64);
            // Legacy metadata lookup is deliberately disabled for timeout isolation.
            Assert.Empty(await repository.FindCommittedPayments([sameEvent], CancellationToken.None));
            sameEvent.PayDate = "14050902";
            Assert.Empty(await repository.FindCommittedPayments([sameEvent], CancellationToken.None));
            IBankReceiptDistributionService distribution = services.GetRequiredService<IBankReceiptDistributionService>();

            await Assert.ThrowsAsync<Aban360.Common.Exceptions.BaseException>(() =>
                distribution.DistributeAsync(import.Id, Guid.NewGuid(), CancellationToken.None));
            for (int attempt = 0; attempt < 2; attempt++)
            {
                BankReceiptDistributionDto result = await distribution.DistributeAsync(import.Id, userId, CancellationToken.None);
                Assert.True(result.RolledBack);
                Assert.Equal(uploaderId, result.UploaderId);
                Assert.Equal(3, result.DistributedCount);
                Assert.Equal(7000, result.DistributedAmount);
                BankReceiptDistributionZone zone = Assert.Single(result.Zones);
                Assert.Equal(2, zone.WaterCount);
                Assert.Equal(3000, zone.WaterAmount);
                Assert.Equal(1, zone.ServiceLinkCount);
                Assert.Equal("UnsupportedPaymentType", Assert.Single(result.Issues).Code);
                await AssertRegionalUnchanged(connection, 1000000);
            }

            // A payment already present in the region must not be redistributed.
            string duplicatePayId = import.Rows[0].PaymentId;
            await connection.ExecuteAsync("""
                INSERT [139999].dbo.vosolab (town,radif,sh_ghabs,sh_pard,pard)
                VALUES (139999,123456,@billId,@duplicatePayId,1000);
                """, new { billId, duplicatePayId });
            BankReceiptDistributionDto duplicate = await distribution.DistributeAsync(import.Id, userId, CancellationToken.None);
            Assert.Equal(2, duplicate.DistributedCount);
            Assert.Equal(6000, duplicate.DistributedAmount);
            Assert.Contains(duplicate.Issues, issue => issue.LineNumber == 2 && issue.Code == "RegionalDuplicate");
            Assert.Equal(1, await connection.ExecuteScalarAsync<int>("SELECT COUNT(*) FROM [139999].dbo.vosolab"));
            Assert.Equal(1000000, await connection.ExecuteScalarAsync<long>("SELECT bed_bes FROM [139999].dbo.members"));
            await connection.ExecuteAsync("DELETE [139999].dbo.vosolab WHERE sh_pard=@duplicatePayId", new { duplicatePayId });

            // A failure after the water INSERT must also roll back that INSERT.
            await connection.ExecuteAsync("UPDATE [139999].dbo.members SET bed_bes=NULL");
            await Assert.ThrowsAsync<Aban360.Common.Exceptions.BaseException>(() =>
                distribution.DistributeAsync(import.Id, userId, CancellationToken.None));
            await AssertRegionalUnchanged(connection, null);
            Assert.Equal(4, await connection.ExecuteScalarAsync<int>(
                "SELECT COUNT(*) FROM Atlas.PaymentPool.Credit WHERE UploaderId=@uploaderId", new { uploaderId }));
            Assert.Equal(BankReceiptImportStatus.Committed,
                (await repository.Get(import.Id, userId, CancellationToken.None)).Status);
            Console.WriteLine("PASS: Atlas bank receipt distribution routes water/service-link, rejects unsupported payments and rolls back all regional writes.");
        }
        finally
        {
            await connection.ExecuteAsync("DROP TABLE IF EXISTS [CustomerWarehouse].dbo.Clients");
            await connection.ExecuteAsync("DROP DATABASE [139999]");
            await connection.ExecuteAsync("DROP DATABASE [Db70]");
        }
    }

    private static async Task AssertRegionalUnchanged(SqlConnection connection, long? debt)
    {
        Assert.Equal(0, await connection.ExecuteScalarAsync<int>("SELECT COUNT(*) FROM [139999].dbo.vosolab"));
        Assert.Equal(0, await connection.ExecuteScalarAsync<int>("SELECT COUNT(*) FROM [139999].dbo.vosolEN"));
        Assert.Equal(debt, await connection.ExecuteScalarAsync<long?>("SELECT bed_bes FROM [139999].dbo.members"));
    }
}
