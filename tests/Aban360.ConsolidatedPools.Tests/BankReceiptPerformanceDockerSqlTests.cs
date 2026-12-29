using System.Data;
using System.Diagnostics;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using Aban360.Common.Extensions;
using Aban360.PaymentPool.Application.Features.BankReceipt.Contracts;
using Aban360.PaymentPool.Application.Features.BankReceipt.Services;
using Aban360.PaymentPool.Domain.Features.BankReceipt.Dto;
using Aban360.PaymentPool.Domain.Features.BankReceipt.Entities;
using Aban360.PaymentPool.Persistence.Features.BankReceipt.Contracts;
using Dapper;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

internal static class BankReceiptPerformanceDockerSqlTests
{
    // Only called on the disposable SQL Server created by Run-DockerIntegration.ps1.
    internal static async Task RunAsync(string database, IServiceProvider services, Guid userId)
    {
        await using SqlConnection connection = new(database);
        await connection.OpenAsync();
        await connection.ExecuteAsync("CREATE DATABASE [Db70]");
        try
        {
            await connection.ExecuteAsync("""
                CREATE TABLE Db70.dbo.T52 (C1 int, C3 int, C9 bigint, C10 bigint);
                INSERT Db70.dbo.T52 VALUES (139999, 91, 1, 999999), (139011, 173, 1, 999999), (131112, 174, 1, 999999);
                """);
            // Deliberately run before Clients exists: a valid tanker receipt must not query it.
            IBankReceiptReconciliationService matcher = services.GetRequiredService<IBankReceiptReconciliationService>();
            BankReceiptRow[] tankerRows = [TankerRow(2, "9901157617311"), TankerRow(3, "9901157717316"), TankerRow(4, "9901157817310")];
            IReadOnlyDictionary<int, BankReceiptMatch> tankerMatches = await matcher.Reconcile(tankerRows, default);
            Assert.Equal(3, tankerMatches.Count);
            Assert.All(tankerMatches.Values, match => Assert.Empty(match.Issues));

            await connection.ExecuteAsync("""
                CREATE TABLE CustomerWarehouse.dbo.Clients (
                    BillId varchar(50) COLLATE Arabic_CI_AS NOT NULL,
                    ZoneId int NOT NULL, CustomerNumber bigint NOT NULL, ToDayJalali varchar(10) NULL);
                WITH numbers AS (
                    SELECT TOP (500000) ROW_NUMBER() OVER (ORDER BY (SELECT NULL)) n
                    FROM sys.all_objects a CROSS JOIN sys.all_objects b CROSS JOIN sys.all_objects c
                )
                INSERT CustomerWarehouse.dbo.Clients (BillId, ZoneId, CustomerNumber)
                SELECT '8' + RIGHT(REPLICATE('0',12)+CONVERT(varchar(12),n),12), 139999, n FROM numbers;
                """, commandTimeout: 120);
            using DataTable customers = new();
            customers.Columns.Add("BillId", typeof(string));
            customers.Columns.Add("ZoneId", typeof(int));
            customers.Columns.Add("CustomerNumber", typeof(long));
            customers.Columns.Add("ToDayJalali", typeof(string));
            for (int i = 0; i < 10000; i++)
            {
                int number = 123456 + i;
                string bill = Bill(number);
                customers.Rows.Add(i % 2 == 0 ? bill : bill.PadLeft(13, '0'), 139999, (long)number, DBNull.Value);
            }
            using (SqlBulkCopy bulk = new(connection))
            {
                bulk.DestinationTableName = "CustomerWarehouse.dbo.Clients";
                bulk.BulkCopyTimeout = 60;
                await bulk.WriteToServerAsync(customers);
            }
            // A historical-only BillId must be rejected; an active BillId with old snapshots must still pass.
            await connection.ExecuteAsync("""
                INSERT CustomerWarehouse.dbo.Clients(BillId,ZoneId,CustomerNumber,ToDayJalali)
                VALUES(@historical,139999,999990,'1405/08/30'),(@active,139999,123457,'1405/08/30'),
                      (@alsoPadded,139999,123456,NULL);
                """, new { historical = Bill(999990), active = Bill(123457).PadLeft(13,'0'), alsoPadded = Bill(123456).PadLeft(13,'0') });
            // Exercise the same idempotent index script that will be installed in production.
            string indexSql = await File.ReadAllTextAsync(Path.Combine(AppContext.BaseDirectory, "CustomerWarehouse", "002_BankReceiptActiveSubscriberIndex.sql"));
            await using (SqlConnection indexConnection = new(database))
            {
                await indexConnection.ExecuteAsync(indexSql, commandTimeout: 180);
                await indexConnection.ExecuteAsync(indexSql, commandTimeout: 180);
            }
            BankReceiptRow[] mixedRows = [tankerRows[0], TankerRow(5, TransactionIdGenerator.GenerateBillId("99011576", "174")), TankerRow(6, Bill(123456))];
            IReadOnlyDictionary<int, BankReceiptMatch> mixedMatches = await matcher.Reconcile(mixedRows, default);
            Assert.Empty(mixedMatches[2].Issues);
            Assert.Contains(mixedMatches[5].Issues, issue => issue.Code == "UnknownBillId");
            Assert.Empty(mixedMatches[6].Issues);
            short bankId = await connection.QuerySingleAsync<short>("SELECT Id FROM Atlas.PaymentPool.Bank WHERE CentralBankCode='14'");
            int uploaderId = await connection.QuerySingleAsync<int>("""
                INSERT Atlas.PaymentPool.Uploader(UserId,Username,BankId,InsertDateTime,InsertRecordCount,Amount)
                OUTPUT INSERTED.Id VALUES(@userId,'performance-test',@bankId,SYSUTCDATETIME(),500003,0);
                """, new { userId, bankId });
            await connection.ExecuteAsync("""
                WITH numbers AS (
                    SELECT TOP (500000) ROW_NUMBER() OVER (ORDER BY (SELECT NULL)) n
                    FROM sys.all_objects a CROSS JOIN sys.all_objects b CROSS JOIN sys.all_objects c
                )
                INSERT Atlas.PaymentPool.Credit(BillId,PaymentId,InvoiceId,InvoiceInstallmentId,Amount,UploaderId,
                    CreditorTypeId,PaymentMethodId,ValidFrom,InsertLogInfo,Hash)
                SELECT '8'+RIGHT(REPLICATE('0',12)+CONVERT(varchar(12),n),12),'123456',NULL,NULL,123000,@uploaderId,
                    1,59,DATEADD(day,-365,SYSUTCDATETIME()),N'{}',CONVERT(varchar(64),n) FROM numbers;
                """, new { uploaderId }, commandTimeout: 120);
            // Legacy credits, even recent ones, are intentionally not checked during timeout isolation.
            // Only a matching exact event hash may be excluded.
            for (int i = 0; i < 3; i++)
            {
                string bill = Bill(123456 + i);
                string pay = Pay(bill, i);
                string reference = i == 2 ? "999999" : (i+1).ToString("D6", CultureInfo.InvariantCulture);
                await connection.ExecuteAsync("""
                    INSERT Atlas.PaymentPool.Credit(BillId,PaymentId,InvoiceId,InvoiceInstallmentId,Amount,UploaderId,
                        CreditorTypeId,PaymentMethodId,ValidFrom,InsertLogInfo,Hash)
                    VALUES(@bill,@pay,NULL,NULL,123000,@uploaderId,1,59,DATEADD(day,@days,SYSUTCDATETIME()),@log,'legacy');
                    """, new { bill, pay, uploaderId, days = i == 1 ? -4 : -1,
                    log = System.Text.Json.JsonSerializer.Serialize(new { PayDate = "14050901", BranchCode = "000001", ReferenceCode = reference }) });
            }
            // Seed one committed exact hash so the load test still proves duplicate protection.
            string exactBill = Bill(123459);
            string exactLine = "0000015914050901" + exactBill.PadLeft(13, '0') +
                Pay(exactBill, 3).PadLeft(13, '0') + "000004";
            string exactHash = Convert.ToHexString(SHA256.HashData(Encoding.ASCII.GetBytes("14:" + exactLine)));
            BankReceiptImport committedImport = new()
            {
                Id = Guid.NewGuid(), UserId = userId, BankId = bankId, FileName = "exact-hash-fixture",
                FileHash = Convert.ToHexString(SHA256.HashData(Encoding.ASCII.GetBytes(exactLine))),
                CreatedAt = DateTime.UtcNow, Status = BankReceiptImportStatus.Committed
            };
            await services.GetRequiredService<IBankReceiptImportRepository>().Create(committedImport, CancellationToken.None);
            await connection.ExecuteAsync("""
                INSERT Atlas.PaymentPool.BankReceiptPaymentKey(Hash,ImportId,LineNumber)
                VALUES(@exactHash,@importId,2);
                """, new { exactHash, importId = committedImport.Id });
            Assert.Equal(510003, await connection.ExecuteScalarAsync<int>("SELECT COUNT(*) FROM CustomerWarehouse.dbo.Clients"));
            IBankReceiptService service = services.GetRequiredService<IBankReceiptService>();
            foreach (int count in new[] { 156, 582, 945, 10000 })
            {
                StringBuilder file = new();
                file.Append("10911414050901").Append((123L*count).ToString("D20", CultureInfo.InvariantCulture))
                    .Append(count.ToString("D12", CultureInfo.InvariantCulture)).AppendLine();
                for (int i = 0; i < count; i++)
                {
                    string bill = Bill(i == count-1 ? 999990 : 123456+i);
                    file.Append("0000015914050901").Append(bill.PadLeft(13,'0'))
                        .Append(Pay(bill,i).PadLeft(13,'0')).Append((i+1).ToString("D6", CultureInfo.InvariantCulture)).AppendLine();
                }
                using MemoryStream stream = new(Encoding.ASCII.GetBytes(file.ToString()));
                Guid id = await service.BankReceiptFlowUploadAsync(stream, "MSK14050901WA001.091", bankId, userId, "performance-test", default);
                BankReceiptDisplayDto preview = await service.BankReceiptFlowValidateAsync(id, userId, default);
                Assert.Equal(count, preview.ActualRecordCount);
                int seconds = count == 10000 ? 60 : 20;
                using CancellationTokenSource deadline = new(TimeSpan.FromSeconds(seconds));
                Stopwatch watch = Stopwatch.StartNew();
                BankReceiptReconcileDto result = await service.BankReceiptFlowReconcileAsync(id, userId, deadline.Token);
                watch.Stop();
                Assert.True(watch.Elapsed < TimeSpan.FromSeconds(seconds), $"Reconciliation exceeded its {seconds}s time budget.");
                Assert.Equal(count, result.TotalCount);
                Assert.Equal(count - 2, result.EligibleCount);
                Assert.Equal(1, result.DuplicateCount);
                Assert.Equal(2, result.ExcludedRecordCount);
                Assert.Equal(123000L*(count-2), result.EligibleAmount);
                Assert.True(result.Rows[0].CanPost); // Recent legacy event, lookup temporarily disabled
                Assert.True(result.Rows[1].CanPost); // Older-than-72h legacy event
                Assert.True(result.Rows[2].CanPost); // Distinct bank reference
                Assert.Contains(result.Rows[3].Issues, issue => issue.Code == "AlreadyPaid"); // Exact event hash
                Assert.Contains(result.Rows[^1].Issues, issue => issue.Code == "UnknownBillId"); // historical-only subscriber
                Assert.True(result.WaterCount > 0 && result.ServiceLinkCount > 0);
                Assert.True(result.CanConfirm);
                Console.WriteLine($"PASS: bank-receipt reconciliation {count} rows, {watch.Elapsed.TotalSeconds:F2}s (budget {seconds}s), 510003 subscriber snapshots and 500000+ historical credits.");
                if (count == 156)
                {
                    int resolvedLine = result.Rows[^1].LineNumber;
                    await connection.ExecuteAsync("""
                        UPDATE Atlas.PaymentPool.BankReceiptDiscrepancy
                        SET Description=N'preserve', DescribedBy=@userId, DescribedAt=SYSUTCDATETIME()
                        WHERE ImportId=@id AND LineNumber=@resolvedLine;
                        UPDATE CustomerWarehouse.dbo.Clients SET ToDayJalali=NULL WHERE BillId=@historical;
                        """, new { id, userId, resolvedLine, historical = Bill(999990) });
                    BankReceiptReconcileDto refreshed = await service.BankReceiptFlowReconcileAsync(id, userId, default);
                    Assert.Equal(1, refreshed.ExcludedRecordCount);
                    Assert.Equal(1, await connection.ExecuteScalarAsync<int>("SELECT COUNT(*) FROM Atlas.PaymentPool.BankReceiptDiscrepancy WHERE ImportId=@id AND IsActive=1", new { id }));
                    Assert.Equal(1, await connection.ExecuteScalarAsync<int>("SELECT COUNT(*) FROM Atlas.PaymentPool.BankReceiptDiscrepancy WHERE ImportId=@id AND LineNumber=@resolvedLine AND IsActive=0 AND Description=N'preserve'", new { id, resolvedLine }));
                    await connection.ExecuteAsync("UPDATE CustomerWarehouse.dbo.Clients SET ToDayJalali='1405/08/30' WHERE BillId=@historical", new { historical = Bill(999990) });
                }
            }
        }
        finally
        {
            await connection.ExecuteAsync("DROP TABLE IF EXISTS CustomerWarehouse.dbo.Clients");
            await connection.ExecuteAsync("DROP DATABASE [Db70]");
        }
    }

    private static string Bill(int number) => TransactionIdGenerator.GenerateBillId(number.ToString(CultureInfo.InvariantCulture), "091");
    private static BankReceiptRow TankerRow(int lineNumber, string billId) => new()
    {
        LineNumber = lineNumber, BillId = billId, PaymentId = TransactionIdGenerator.GeneratePaymentId(123000, billId, "100")
    };
    private static string Pay(string bill, int index) => TransactionIdGenerator.GeneratePaymentId(123000,bill,index % 2 == 0 ? "100" : "000");
}
