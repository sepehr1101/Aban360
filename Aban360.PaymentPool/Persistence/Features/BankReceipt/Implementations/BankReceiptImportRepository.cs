using Aban360.Common.Exceptions;
using Aban360.PaymentPool.Application.Features.BankReceipt.Implementations;
using Aban360.PaymentPool.Domain.Features.BankReceipt.Dto;
using Aban360.PaymentPool.Domain.Features.BankReceipt.Entities;
using Aban360.PaymentPool.Persistence.Features.BankReceipt.Contracts;
using Dapper;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.Configuration;
using System.Data;
using System.Diagnostics;
using Microsoft.Extensions.Logging;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace Aban360.PaymentPool.Persistence.Features.BankReceipt.Implementations
{
    internal sealed class BankReceiptImportRepository : BankReceiptAtlasConnection, IBankReceiptImportRepository
    {
        private readonly ILogger<BankReceiptImportRepository>? _logger;
        public BankReceiptImportRepository(IConfiguration configuration, ILogger<BankReceiptImportRepository>? logger = null) : base(configuration)
        {
            _logger = logger;
        }

        public async Task Create(BankReceiptImport import, CancellationToken cancellationToken)
        {
            using var connection = CreateAtlasConnection();
            try
            {
                await connection.ExecuteAsync(new CommandDefinition(@"
                    INSERT INTO [PaymentPool].[BankReceiptImport]
                        (Id, UserId, FileHash, Status, Version, Payload, BankId, UploadedAt)
                    VALUES (@Id, @UserId, @FileHash, @Status, @Version, @Payload, @BankId, @UploadedAt)",
                    new { import.Id, import.UserId, import.FileHash, import.BankId, UploadedAt = import.CreatedAt, Status = (int)import.Status, import.Version, Payload = JsonSerializer.Serialize(import) },
                    commandTimeout: BankReceiptTimeout.CommandTimeoutSeconds, cancellationToken: cancellationToken));
            }
            catch (SqlException ex) when (ex.Number is 2601 or 2627)
            {
                throw new BaseException("این فایل قبلاً بارگذاری شده است.");
            }
        }

        public async Task<BankReceiptImport> Get(Guid id, Guid userId, CancellationToken cancellationToken)
        {
            using var connection = CreateAtlasConnection();
            var payload = await connection.QuerySingleOrDefaultAsync<string>(new CommandDefinition(@"
                SELECT Payload FROM [PaymentPool].[BankReceiptImport] WHERE Id=@id AND UserId=@userId AND IsDeleted=0",
                new { id, userId }, commandTimeout: BankReceiptTimeout.CommandTimeoutSeconds, cancellationToken: cancellationToken));
            return payload == null ? throw new BaseException("فایل یافت نشد یا دسترسی ندارید.")
                : JsonSerializer.Deserialize<BankReceiptImport>(payload)!;
        }

        public async Task<IReadOnlyList<BankReceiptFileListItemDto>> List(Guid userId, int page, int pageSize, CancellationToken cancellationToken)
        {
            using var connection = CreateAtlasConnection();
            var files = await connection.QueryAsync<BankReceiptFileListItemDto>(new CommandDefinition(@"
                WITH FilePage AS (
                    SELECT Id, BankId, UploadedAt, Status, Payload
                    FROM [PaymentPool].[BankReceiptImport]
                    WHERE UserId=@userId AND IsDeleted=0
                    ORDER BY UploadedAt DESC, Id DESC
                    OFFSET @offset ROWS FETCH NEXT @pageSize ROWS ONLY
                )
                SELECT f.Id, f.BankId, f.UploadedAt, f.Status,
                       JSON_VALUE(f.Payload, '$.FileName') AS FileName,
                       JSON_VALUE(f.Payload, '$.BankName') AS BankName,
                       CASE WHEN f.Status <> 0 THEN TRY_CONVERT(int, JSON_VALUE(f.Payload, '$.DataRowCount')) END AS RecordCount,
                       CASE WHEN f.Status <> 0 THEN COALESCE(t.Amount, 0) END AS Amount
                FROM FilePage f
                OUTER APPLY (
                    SELECT SUM(r.Amount) AS Amount
                    FROM OPENJSON(CASE WHEN f.Status <> 0 THEN JSON_QUERY(f.Payload, '$.Rows') END)
                    WITH (Amount bigint '$.Amount') r
                ) t
                ORDER BY f.UploadedAt DESC, f.Id DESC",
                new { userId, offset = (long)(page - 1) * pageSize, pageSize }, commandTimeout: BankReceiptTimeout.CommandTimeoutSeconds, cancellationToken: cancellationToken));
            return files.AsList();
        }

        public async Task Save(BankReceiptImport import, int expectedVersion, CancellationToken cancellationToken)
        {
            // Build both payloads before taking the write locks in Atlas.
            import.Version = expectedVersion + 1;
            string payload = JsonSerializer.Serialize(import);
            BankReceiptDiscrepancy[] discrepancies = import.Rows.Where(row => row.IsExcluded).Select(row =>
                new BankReceiptDiscrepancy
                {
                    ImportId = import.Id, LineNumber = row.LineNumber, UploadedAt = import.CreatedAt,
                    BankName = import.BankName, FileName = import.FileName, BillId = row.BillId,
                    PaymentId = row.PaymentId, PayDate = row.PayDate, Amount = row.Amount,
                    RawData = row.RawData, IsActive = true, Reasons = row.ExclusionReasons
                }).ToArray();
            string snapshots = JsonSerializer.Serialize(discrepancies);
            using SqlConnection connection = CreateAtlasConnection();
            await BankReceiptTimeout.RunAsync("Atlas / برقراری اتصال برای ذخیره مغایرت‌ها", () => connection.OpenAsync(cancellationToken));
            using SqlTransaction transaction = connection.BeginTransaction();
            int count = await BankReceiptTimeout.RunAsync($"Atlas.BankReceiptImport / ذخیره Payload فایل ({import.Rows.Count} رکورد)",
                () => connection.ExecuteAsync(new CommandDefinition(@"
                UPDATE [PaymentPool].[BankReceiptImport] SET Payload=@Payload, Version=@Version, Status=@Status
                WHERE Id=@Id AND UserId=@UserId AND Version=@expectedVersion AND Status IN (0, 1, 2) AND IsDeleted=0",
                new { import.Id, import.UserId, import.Version, Status = (int)import.Status, Payload = payload, expectedVersion },
                transaction, commandTimeout: BankReceiptTimeout.CommandTimeoutSeconds, cancellationToken: cancellationToken)));
            if (count != 1) throw new BaseException("وضعیت فایل تغییر کرده است. اطلاعات را دوباره دریافت کنید.");
            if (discrepancies.Length != 0)
            {
                await BankReceiptTimeout.RunAsync($"Atlas.BankReceiptDiscrepancy / درج و به‌روزرسانی مغایرت‌ها ({discrepancies.Length} رکورد)",
                    () => connection.ExecuteAsync(new CommandDefinition("""
                    SELECT rowInfo.LineNumber, source.value AS Snapshot
                    INTO #ReceiptDiscrepancies
                    FROM OPENJSON(@snapshots) source
                    CROSS APPLY OPENJSON(source.value) WITH (LineNumber int) rowInfo;

                    UPDATE d SET IsActive = 0
                    FROM [PaymentPool].[BankReceiptDiscrepancy] d
                    WHERE d.ImportId = @Id AND d.IsActive = 1
                      AND NOT EXISTS (SELECT 1 FROM #ReceiptDiscrepancies s WHERE s.LineNumber = d.LineNumber);

                    UPDATE d SET Snapshot = s.Snapshot, IsActive = 1
                    FROM [PaymentPool].[BankReceiptDiscrepancy] d
                    INNER JOIN #ReceiptDiscrepancies s ON s.LineNumber = d.LineNumber
                    WHERE d.ImportId = @Id;

                    INSERT INTO [PaymentPool].[BankReceiptDiscrepancy]
                        (ImportId, LineNumber, UserId, UploadedAt, IsActive, Snapshot)
                    SELECT @Id, s.LineNumber, @UserId, @CreatedAt, 1, s.Snapshot
                    FROM #ReceiptDiscrepancies s
                    WHERE NOT EXISTS (
                        SELECT 1 FROM [PaymentPool].[BankReceiptDiscrepancy] d
                        WHERE d.ImportId = @Id AND d.LineNumber = s.LineNumber
                    );
                    """, new
                {
                    import.Id, import.UserId, import.CreatedAt,
                    snapshots
                }, transaction, commandTimeout: BankReceiptTimeout.CommandTimeoutSeconds, cancellationToken: cancellationToken)));
            }
            else
            {
                await BankReceiptTimeout.RunAsync("Atlas.BankReceiptDiscrepancy / غیرفعال‌سازی مغایرت‌های قبلی همین فایل",
                    () => connection.ExecuteAsync(new CommandDefinition(@"
                    UPDATE [PaymentPool].[BankReceiptDiscrepancy] SET IsActive=0 WHERE ImportId=@Id AND IsActive=1",
                    new { import.Id }, transaction, commandTimeout: BankReceiptTimeout.CommandTimeoutSeconds, cancellationToken: cancellationToken)));
            }
            BankReceiptTimeout.Run("Atlas / Commit ذخیره نتیجه مغایرت‌گیری", transaction.Commit);
        }

        public async Task<IReadOnlySet<string>> FindCommittedPayments(IEnumerable<BankReceiptRow> rows, CancellationToken cancellationToken)
        {
            BankReceiptRow[] candidates = rows.ToArray();
            if (candidates.Length == 0) return new HashSet<string>();
            Stopwatch timer = Stopwatch.StartNew();
            try
            {
                using SqlConnection connection = CreateAtlasConnection();
                await BankReceiptTimeout.RunAsync("Atlas / برقراری اتصال برای کنترل تکراری‌ها", () => connection.OpenAsync(cancellationToken));
                return await FindCommittedPayments(connection, null, candidates, cancellationToken);
            }
            finally
            {
                _logger?.LogInformation("Bank receipt duplicate lookup: {Count} rows in {ElapsedMs} ms", candidates.Length, timer.ElapsedMilliseconds);
            }
        }

        private static async Task<IReadOnlySet<string>> FindCommittedPayments(SqlConnection connection,
            SqlTransaction? transaction, IEnumerable<BankReceiptRow> rows, CancellationToken cancellationToken)
        {
            HashSet<string> found = new();
            int batchNumber = 0;
            foreach (BankReceiptRow[] batch in rows.Chunk(1000))
            {
                batchNumber++;
                // Exact event hashes use the primary key; no historical bill/payment pair scan.
                IEnumerable<string> exact = await BankReceiptTimeout.RunAsync(
                    $"Atlas.BankReceiptPaymentKey / کنترل هش پرداخت تکراری (بسته {batchNumber}، {batch.Length} رکورد)",
                    () => connection.QueryAsync<string>(new CommandDefinition("""
                    SELECT Hash FROM [PaymentPool].[BankReceiptPaymentKey] WHERE Hash IN @hashes
                    """, new { hashes = batch.Select(r => r.Hash).Distinct().Select(hash => new DbString { Value = hash, IsAnsi = true, Length = 64 }).ToArray() }, transaction,
                    commandTimeout: BankReceiptTimeout.CommandTimeoutSeconds, cancellationToken: cancellationToken)));
                found.UnionWith(exact);

                // TEMPORARILY DISABLED: isolate the legacy Credit lookup while diagnosing timeouts.
                // The exact event hash above, including the final transactional check, remains active.
                // Re-enable this block only after the hash-only path is verified on production data.
                /*
                DateTime since = DateTime.UtcNow.AddDays(-3);
                // Compatibility with receipts recorded before event hashes were introduced.
                // Only recent Atlas credits with identical bank/date/branch/reference/channel qualify.
                BankReceiptRow[] remaining = batch.Where(r => !found.Contains(r.Hash)).ToArray();
                if (remaining.Length == 0) continue;
                string payload = JsonSerializer.Serialize(remaining.Select(r => new
                { r.Hash, r.BillId, r.PaymentId, r.BankCode, r.PayDate, r.BranchCode, r.ReferenceCode, r.ChannelType }));
                IEnumerable<string> recent = await connection.QueryAsync<string>(new CommandDefinition("""
                    SELECT DISTINCT i.Hash
                    FROM OPENJSON(@payload) WITH (Hash varchar(64), BillId nvarchar(13), PaymentId nvarchar(13),
                        BankCode nvarchar(2), PayDate nvarchar(8), BranchCode nvarchar(6), ReferenceCode nvarchar(6), ChannelType smallint) i
                    INNER JOIN [PaymentPool].[Credit] c ON c.BillId IN (i.BillId, RIGHT(REPLICATE('0',13)+i.BillId,13))
                        AND c.PaymentId IN (i.PaymentId, RIGHT(REPLICATE('0',13)+i.PaymentId,13))
                        AND c.ValidFrom >= @since AND c.ValidTo IS NULL AND c.PaymentMethodId = i.ChannelType
                    INNER JOIN [PaymentPool].[Uploader] u ON u.Id = c.UploaderId
                    INNER JOIN [PaymentPool].[Bank] b ON b.Id = u.BankId AND b.CentralBankCode = i.BankCode
                    CROSS APPLY (SELECT CASE WHEN ISJSON(c.InsertLogInfo)=1 THEN c.InsertLogInfo ELSE N'{}' END AS LogInfo) j
                    WHERE JSON_VALUE(j.LogInfo,'$.PayDate') = i.PayDate
                      AND JSON_VALUE(j.LogInfo,'$.BranchCode') = i.BranchCode
                      AND JSON_VALUE(j.LogInfo,'$.ReferenceCode') = i.ReferenceCode;
                    """, new { payload, since }, transaction, commandTimeout: BankReceiptTimeout.CommandTimeoutSeconds, cancellationToken: cancellationToken));
                found.UnionWith(recent);
                */
            }
            return found;
        }

        public async Task<int> Commit(BankReceiptImport import, int expectedVersion, CancellationToken cancellationToken)
        {
            var payments = import.Rows.Where(r => r.CanPost).ToArray();
            if (import.Status != BankReceiptImportStatus.Reconciled || import.HasBlockingFileIssues || payments.Length == 0)
                throw new BaseException("فایل آماده ثبت نیست.");
            using var connection = CreateAtlasConnection();
            await connection.OpenAsync(cancellationToken);
            using var transaction = connection.BeginTransaction(IsolationLevel.Serializable);
            try
            {
                // Claim this exact version before writing any payment. Rollback releases the claim.
                int claimed = await connection.ExecuteAsync(new CommandDefinition(@"
                    UPDATE [PaymentPool].[BankReceiptImport] SET Status=3
                    WHERE Id=@Id AND UserId=@UserId AND Version=@expectedVersion AND Status=2 AND IsDeleted=0",
                    new { import.Id, import.UserId, expectedVersion }, transaction, commandTimeout: BankReceiptTimeout.CommandTimeoutSeconds, cancellationToken: cancellationToken));
                if (claimed != 1) throw new BaseException("فایل ثبت شده یا وضعیت آن تغییر کرده است.");
                if ((await FindCommittedPayments(connection, transaction, payments, cancellationToken)).Count != 0)
                    throw new BaseException("حداقل یکی از پرداخت‌ها قبلاً ثبت شده است. تطبیق وصولی‌ها را دوباره اجرا کنید.");
                var uploaderId = await connection.QuerySingleAsync<int>(new CommandDefinition(@"
                    INSERT INTO [PaymentPool].[Uploader]
                        (UserId, Username, BankId, InsertDateTime, InsertRecordCount, Amount)
                    OUTPUT INSERTED.Id
                    VALUES (@UserId, @Username, @BankId, @CreatedAt, @Count, @Amount)",
                    new { import.UserId, import.Username, import.BankId, CreatedAt = DateTime.UtcNow,
                        Count = payments.Length, Amount = payments.Sum(r => r.Amount) },
                    transaction, commandTimeout: BankReceiptTimeout.CommandTimeoutSeconds, cancellationToken: cancellationToken));
                await connection.ExecuteAsync(new CommandDefinition(@"
                    CREATE TABLE #BankReceiptPayments (
                        Hash varchar(64) NOT NULL,
                        LineNumber int NOT NULL,
                        BillId nvarchar(13) COLLATE DATABASE_DEFAULT NOT NULL,
                        PaymentId nvarchar(13) COLLATE DATABASE_DEFAULT NOT NULL,
                        Amount bigint NOT NULL,
                        ChannelType smallint NOT NULL,
                        InsertLogInfo nvarchar(max) NOT NULL
                    );", transaction: transaction, commandTimeout: BankReceiptTimeout.CommandTimeoutSeconds, cancellationToken: cancellationToken));

                using var batch = new DataTable();
                batch.Columns.Add("Hash", typeof(string));
                batch.Columns.Add("LineNumber", typeof(int));
                batch.Columns.Add("BillId", typeof(string));
                batch.Columns.Add("PaymentId", typeof(string));
                batch.Columns.Add("Amount", typeof(long));
                batch.Columns.Add("ChannelType", typeof(short));
                batch.Columns.Add("InsertLogInfo", typeof(string));
                foreach (var row in payments)
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    batch.Rows.Add(row.Hash, row.LineNumber, row.BillId, row.PaymentId, row.Amount, row.ChannelType,
                        JsonSerializer.Serialize(new { import.Id, import.UserId, row.LineNumber, row.PayDate, row.ReferenceCode, row.BranchCode }));
                }

                using (var bulk = new SqlBulkCopy(connection, SqlBulkCopyOptions.Default, transaction))
                {
                    bulk.DestinationTableName = "#BankReceiptPayments";
                    bulk.BulkCopyTimeout = BankReceiptTimeout.CommandTimeoutSeconds;
                    foreach (DataColumn column in batch.Columns)
                        bulk.ColumnMappings.Add(column.ColumnName, column.ColumnName);
                    await bulk.WriteToServerAsync(batch, cancellationToken);
                }

                await connection.ExecuteAsync(new CommandDefinition(@"
                    INSERT INTO [PaymentPool].[BankReceiptPaymentKey] (Hash, ImportId, LineNumber)
                    SELECT Hash, @ImportId, LineNumber FROM #BankReceiptPayments;

                    INSERT INTO [PaymentPool].[Credit]
                        (BillId, PaymentId, InvoiceId, InvoiceInstallmentId, Amount, UploaderId,
                         CreditorTypeId, PaymentMethodId, ValidFrom, InsertLogInfo, Hash)
                    SELECT BillId, PaymentId, NULL, NULL, Amount, @uploaderId,
                           1, ChannelType, @now, InsertLogInfo, Hash
                    FROM #BankReceiptPayments;",
                    new { ImportId = import.Id, uploaderId, now = DateTime.UtcNow },
                    transaction, commandTimeout: BankReceiptTimeout.CommandTimeoutSeconds, cancellationToken: cancellationToken));
                import.UploaderId = uploaderId;
                import.Status = BankReceiptImportStatus.Committed;
                import.Version = expectedVersion + 1;
                await connection.ExecuteAsync(new CommandDefinition(@"
                    UPDATE [PaymentPool].[BankReceiptImport] SET Payload=@payload, Version=@Version WHERE Id=@Id",
                    new { import.Id, import.Version, payload = JsonSerializer.Serialize(import) }, transaction, commandTimeout: BankReceiptTimeout.CommandTimeoutSeconds, cancellationToken: cancellationToken));
                transaction.Commit();
                return uploaderId;
            }
            catch (SqlException ex) when (ex.Number is 2601 or 2627)
            {
                transaction.Rollback();
                throw new BaseException("حداقل یکی از پرداخت‌ها قبلاً ثبت شده است. مغایرت‌گیری را دوباره اجرا کنید.");
            }
        }
    }
}
