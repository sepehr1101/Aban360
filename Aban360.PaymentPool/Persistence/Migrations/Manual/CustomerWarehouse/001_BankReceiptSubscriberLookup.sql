-- Run in CustomerWarehouse. Read-only by default; opt in to create the missing index after reviewing the result.
SET NOCOUNT ON;
IF DB_NAME() <> N'CustomerWarehouse' THROW 51010, N'CustomerWarehouse required.', 1;
DECLARE @CreateMissingIndex bit = 0;
SELECT name, is_read_committed_snapshot_on, snapshot_isolation_state_desc
FROM sys.databases WHERE database_id=DB_ID();
DECLARE @Clients int = OBJECT_ID(N'dbo.Clients', N'U');
IF @Clients IS NULL THROW 51011, N'dbo.Clients not found.', 1;

SELECT c.name AS ColumnName, t.name AS SqlType, c.max_length AS MaxLengthBytes, c.collation_name AS Collation
FROM sys.columns c JOIN sys.types t ON c.user_type_id = t.user_type_id
WHERE c.object_id = @Clients AND c.name IN ('BillId','ToDayJalali');

SELECT i.name AS IndexName, i.type_desc AS IndexType, i.is_disabled AS IsDisabled, i.has_filter AS HasFilter,
       ic.key_ordinal AS KeyOrdinal, ic.is_included_column AS IsIncluded, c.name AS ColumnName
FROM sys.indexes i JOIN sys.index_columns ic ON i.object_id=ic.object_id AND i.index_id=ic.index_id
JOIN sys.columns c ON ic.object_id=c.object_id AND ic.column_id=c.column_id
WHERE i.object_id=@Clients AND c.name IN ('BillId','ToDayJalali')
ORDER BY i.name, ic.is_included_column, ic.key_ordinal;

IF EXISTS (SELECT 1 FROM sys.indexes i JOIN sys.index_columns ic ON i.object_id=ic.object_id AND i.index_id=ic.index_id
    JOIN sys.columns c ON ic.object_id=c.object_id AND ic.column_id=c.column_id
    WHERE i.object_id=@Clients AND i.type IN (1,2) AND i.is_disabled=0 AND i.is_hypothetical=0
      AND (i.has_filter=0 OR REPLACE(REPLACE(REPLACE(REPLACE(REPLACE(UPPER(i.filter_definition),'[',''),']',''),'(',''),')',''),' ','')='TODAYJALALIISNULL')
      AND ic.key_ordinal=1 AND c.name='BillId')
BEGIN
    PRINT 'An enabled BillId-leading index for all or current snapshots exists. Review coverage; do not create a duplicate.';
    RETURN;
END;
PRINT 'No enabled BillId-leading index for all or current snapshots found. The subscriber lookup may scan Clients.';
IF @CreateMissingIndex = 0 RETURN;
IF NOT EXISTS (SELECT 1 FROM sys.columns WHERE object_id=@Clients AND name='BillId'
    AND max_length BETWEEN 1 AND 900 AND system_type_id IN (167,175,231,239))
    THROW 51012, N'BillId type/length needs manual index review.', 1;
CREATE NONCLUSTERED INDEX IX_Clients_BankReceipt_BillId ON dbo.Clients(BillId)
    INCLUDE(ToDayJalali)
    WHERE ToDayJalali IS NULL;
