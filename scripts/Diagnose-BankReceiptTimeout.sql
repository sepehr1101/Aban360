-- SQL Server 2022. Run as a separate SSMS session while /bank-receipt/{id}/reconcile is waiting.
-- Run on both SQL instances if Atlas/CustomerWarehouse and Aban360 are on separate servers.
-- Read-only. No schema/index changes, no NOLOCK, no payment details or raw query text returned.
-- VIEW SERVER PERFORMANCE STATE is needed for server-wide request/plan-cache visibility.
SET NOCOUNT ON;
SET LOCK_TIMEOUT 5000;

DECLARE @ImportId uniqueidentifier = NULL; -- Optional: ID from the reconcile API URL.

SELECT CAST(SERVERPROPERTY('ServerName') AS nvarchar(128)) AS ServerName,
       SYSDATETIME() AS CapturedAt;

-- Capture current waits first: these can disappear as soon as the application times out.
BEGIN TRY
    SELECT r.session_id, DB_NAME(r.database_id) AS DatabaseName,
           CASE
               WHEN t.text LIKE '%BankReceiptDiscrepancy%' THEN 'Discrepancies'
               WHEN t.text LIKE '%BankReceiptPaymentKey%' THEN 'Duplicate lookup'
               WHEN t.text LIKE '%#ReceiptInput%' THEN 'Clients lookup'
               WHEN t.text LIKE '%T52%' AND (t.text LIKE '%cityCodes%' OR t.text LIKE '%TRY_CONVERT(int, C3)%') THEN 'T52 lookup'
               WHEN t.text LIKE '%BankReceiptImport%' THEN 'Import read/save/list'
               WHEN t.text LIKE '%PaymentPool%Bank%' THEN 'Bank lookup'
               WHEN DB_NAME(r.database_id) = 'Aban360' AND t.text LIKE '%UserPool%User%' THEN 'Possible authentication/user lookup'
               ELSE 'Other request'
           END AS Operation,
           r.status, r.command, r.total_elapsed_time AS ElapsedMs, r.cpu_time AS CpuMs,
           r.logical_reads, r.reads, r.writes, r.wait_type, r.wait_time AS WaitMs,
           r.blocking_session_id, b.status AS BlockerSessionStatus,
           b.open_transaction_count AS BlockerOpenTransactions,
           br.command AS BlockerCommand, br.wait_type AS BlockerWaitType,
           br.blocking_session_id AS NextBlockerSessionId
    FROM sys.dm_exec_requests r
    OUTER APPLY sys.dm_exec_sql_text(r.sql_handle) t
    LEFT JOIN sys.dm_exec_sessions b ON b.session_id = r.blocking_session_id
    LEFT JOIN sys.dm_exec_requests br ON br.session_id = r.blocking_session_id
    WHERE r.session_id <> @@SPID
      AND (DB_NAME(r.database_id) IN ('Atlas','CustomerWarehouse','Db70','Aban360')
           OR t.text LIKE '%BankReceiptImport%' OR t.text LIKE '%#ReceiptInput%'
           OR t.text LIKE '%BankReceiptPaymentKey%' OR t.text LIKE '%BankReceiptDiscrepancy%')
    ORDER BY r.total_elapsed_time DESC;
END TRY
BEGIN CATCH
    SELECT 'Active requests unavailable' AS Diagnostic, ERROR_NUMBER() AS ErrorNumber, ERROR_MESSAGE() AS ErrorMessage;
END CATCH;

SELECT name AS DatabaseName, is_read_committed_snapshot_on, snapshot_isolation_state_desc
FROM sys.databases WHERE name IN ('Atlas','CustomerWarehouse','Db70','Aban360');

-- Inspect the real schema and indexes, rather than relying on migration scripts.
DECLARE @db sysname, @sql nvarchar(max);
DECLARE databases CURSOR LOCAL FAST_FORWARD FOR
    SELECT name FROM sys.databases
    WHERE name IN ('Atlas','CustomerWarehouse','Db70') AND state = 0 AND HAS_DBACCESS(name) = 1;
OPEN databases;
FETCH NEXT FROM databases INTO @db;
WHILE @@FETCH_STATUS = 0
BEGIN
    SET @sql = N'USE ' + QUOTENAME(@db) + N';
    SELECT DB_NAME() AS DatabaseName, s.name AS SchemaName, t.name AS TableName,
           SUM(p.rows) AS ApproxRows
    FROM sys.tables t JOIN sys.schemas s ON s.schema_id = t.schema_id
    JOIN sys.partitions p ON p.object_id = t.object_id AND p.index_id IN (0,1)
    WHERE (s.name = ''dbo'' AND t.name IN (''Clients'',''T52''))
       OR (s.name = ''PaymentPool'' AND t.name IN (''BankReceiptImport'',''BankReceiptPaymentKey'',''BankReceiptDiscrepancy''))
    GROUP BY s.name, t.name;

    SELECT DB_NAME() AS DatabaseName, s.name AS SchemaName, t.name AS TableName,
           c.name AS ColumnName, ty.name AS SqlType, c.max_length, c.collation_name,
           i.name AS IndexName, i.type_desc, i.is_disabled, i.filter_definition,
           ic.key_ordinal, ic.is_included_column
    FROM sys.tables t JOIN sys.schemas s ON s.schema_id = t.schema_id
    JOIN sys.columns c ON c.object_id = t.object_id
    JOIN sys.types ty ON ty.user_type_id = c.user_type_id
    LEFT JOIN sys.index_columns ic ON ic.object_id = c.object_id AND ic.column_id = c.column_id
    LEFT JOIN sys.indexes i ON i.object_id = ic.object_id AND i.index_id = ic.index_id
    WHERE (s.name = ''dbo'' AND t.name = ''Clients'' AND c.name IN (''BillId'',''ToDayJalali''))
       OR (s.name = ''dbo'' AND t.name = ''T52'' AND c.name = ''C3'')
       OR (s.name = ''PaymentPool'' AND t.name IN (''BankReceiptImport'',''BankReceiptPaymentKey'',''BankReceiptDiscrepancy'')
           AND c.name IN (''Id'',''ImportId'',''LineNumber'',''Hash'',''Payload'',''Snapshot''))
    ORDER BY t.name, c.name, i.name;';
    BEGIN TRY
        EXEC sys.sp_executesql @sql;
    END TRY
    BEGIN CATCH
        SELECT @db AS DatabaseName, ERROR_NUMBER() AS ErrorNumber, ERROR_MESSAGE() AS ErrorMessage;
    END CATCH;
    FETCH NEXT FROM databases INTO @db;
END;
CLOSE databases;
DEALLOCATE databases;

-- Optional exact size of the stored file payload. No customer data is displayed.
IF @ImportId IS NOT NULL AND DB_ID('Atlas') IS NOT NULL AND HAS_DBACCESS('Atlas') = 1
BEGIN
BEGIN TRY
    EXEC sys.sp_executesql N'SELECT Status, Version, DATALENGTH(Payload) AS PayloadBytes
        FROM Atlas.PaymentPool.BankReceiptImport WHERE Id=@id;', N'@id uniqueidentifier', @id=@ImportId;
    EXEC sys.sp_executesql N'SELECT COUNT_BIG(*) AS DiscrepancyCount,
        COALESCE(SUM(CONVERT(bigint,DATALENGTH(Snapshot))),0) AS SnapshotBytes
        FROM Atlas.PaymentPool.BankReceiptDiscrepancy WHERE ImportId=@id AND IsActive=1;', N'@id uniqueidentifier', @id=@ImportId;
END TRY
BEGIN CATCH
    SELECT 'Payload metadata unavailable' AS Diagnostic, ERROR_NUMBER() AS ErrorNumber, ERROR_MESSAGE() AS ErrorMessage;
END CATCH;
END;

-- HTTP status and end-to-end durations, if the recently added metrics table is deployed.
IF DB_ID('Aban360') IS NOT NULL AND HAS_DBACCESS('Aban360') = 1
   AND OBJECT_ID('Aban360.dbo.HttpRequestMetrics','U') IS NOT NULL
BEGIN
    BEGIN TRY
        EXEC sys.sp_executesql N'SELECT TOP (30) TimeStamp, RouteTemplate, StatusCode,
            CONVERT(decimal(20,2),ElapsedMilliseconds) AS ElapsedMs, TraceId
            FROM Aban360.dbo.HttpRequestMetrics
            WHERE TimeStamp >= DATEADD(hour,-1,SYSDATETIME()) AND RouteTemplate LIKE ''%bank-receipt%reconcile%''
            ORDER BY TimeStamp DESC, Id DESC;';
    END TRY
    BEGIN CATCH
        SELECT 'HTTP metrics unavailable' AS Diagnostic, ERROR_NUMBER() AS ErrorNumber, ERROR_MESSAGE() AS ErrorMessage;
    END CATCH;
END;

-- Cached completed statements: elapsed time includes waits. An aborted/timed-out
-- statement may not be present; the live request result above is more important.
BEGIN TRY
    SELECT TOP (40) q.Operation, qs.last_execution_time, qs.execution_count,
           CONVERT(decimal(20,2),qs.last_elapsed_time/1000.0) AS LastElapsedMs,
           CONVERT(decimal(20,2),qs.max_elapsed_time/1000.0) AS MaxElapsedMs,
           CONVERT(decimal(20,2),qs.last_worker_time/1000.0) AS LastCpuMs,
           qs.last_logical_reads, qs.max_logical_reads, qs.last_logical_writes
    FROM sys.dm_exec_query_stats qs
    CROSS APPLY sys.dm_exec_sql_text(qs.sql_handle) t
    CROSS APPLY (SELECT SUBSTRING(t.text, (qs.statement_start_offset / 2) + 1,
        ((CASE WHEN qs.statement_end_offset = -1 THEN DATALENGTH(t.text) ELSE qs.statement_end_offset END
          - qs.statement_start_offset) / 2) + 1) AS StatementText) st
    CROSS APPLY (SELECT CASE
        WHEN st.StatementText LIKE '%BankReceiptDiscrepancy%' THEN 'Discrepancies'
        WHEN st.StatementText LIKE '%BankReceiptPaymentKey%' THEN 'Duplicate lookup'
        WHEN st.StatementText LIKE '%#ReceiptInput%' THEN 'Clients lookup / temp input'
        WHEN st.StatementText LIKE '%T52%' AND (st.StatementText LIKE '%cityCodes%' OR st.StatementText LIKE '%TRY_CONVERT(int, C3)%') THEN 'T52 lookup'
        WHEN st.StatementText LIKE '%BankReceiptImport%' THEN 'Import read/save/list'
        END AS Operation) q
    WHERE qs.last_execution_time >= DATEADD(hour,-24,GETDATE()) AND q.Operation IS NOT NULL
      AND st.StatementText NOT LIKE '%sys.dm_exec_query_stats%'
      AND st.StatementText NOT LIKE '%sys.dm_exec_requests%'
    ORDER BY qs.last_execution_time DESC;
END TRY
BEGIN CATCH
    SELECT 'Cached query statistics unavailable' AS Diagnostic, ERROR_NUMBER() AS ErrorNumber, ERROR_MESSAGE() AS ErrorMessage;
END CATCH;

SET LOCK_TIMEOUT -1;
