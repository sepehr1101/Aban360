-- Run on the CustomerWarehouse SQL Server (SQL Server 2022 Enterprise).
-- Creates only the missing covering index; does not change any customer rows.
USE [CustomerWarehouse];
SET NOCOUNT ON;
SET ANSI_NULLS ON;
SET ANSI_PADDING ON;
SET ANSI_WARNINGS ON;
SET ARITHABORT ON;
SET CONCAT_NULL_YIELDS_NULL ON;
SET QUOTED_IDENTIFIER ON;
SET NUMERIC_ROUNDABORT OFF;
DECLARE @Clients int = OBJECT_ID(N'dbo.Clients', N'U');
IF @Clients IS NULL THROW 51011, N'dbo.Clients not found.', 1;

-- An existing BillId-leading index is sufficient only if it covers the active-row predicate.
IF EXISTS (
    SELECT 1 FROM sys.indexes i
    WHERE i.object_id = @Clients AND i.type IN (1, 2)
      AND i.is_disabled = 0 AND i.is_hypothetical = 0
      AND (i.has_filter = 0 OR
           REPLACE(REPLACE(REPLACE(REPLACE(REPLACE(UPPER(i.filter_definition),'[',''),']',''),'(',''),')',''),' ','') = 'TODAYJALALIISNULL')
      AND EXISTS (SELECT 1 FROM sys.index_columns ic JOIN sys.columns c
          ON c.object_id = ic.object_id AND c.column_id = ic.column_id
          WHERE ic.object_id = i.object_id AND ic.index_id = i.index_id AND ic.key_ordinal = 1 AND c.name = 'BillId')
      AND (i.type = 1 OR EXISTS (SELECT 1 FROM sys.index_columns ic JOIN sys.columns c
          ON c.object_id = ic.object_id AND c.column_id = ic.column_id
          WHERE ic.object_id = i.object_id AND ic.index_id = i.index_id AND c.name = 'ToDayJalali'))
)
BEGIN
    PRINT 'A suitable BillId-leading covering index already exists; no index created.';
    RETURN;
END;

IF EXISTS (SELECT 1 FROM sys.indexes WHERE object_id = @Clients AND name = N'IX_Clients_BankReceipt_BillId')
    THROW 51013, N'An index with this name exists but is not suitable. Review it manually.', 1;
IF NOT EXISTS (SELECT 1 FROM sys.columns WHERE object_id = @Clients AND name = 'BillId'
    AND max_length BETWEEN 1 AND 900 AND system_type_id IN (167,175,231,239))
    THROW 51012, N'BillId type/length needs manual index review.', 1;

-- Online build reduces blocking; schedule during a low-traffic period anyway.
CREATE NONCLUSTERED INDEX IX_Clients_BankReceipt_BillId ON dbo.Clients(BillId)
    INCLUDE(ToDayJalali)
    WHERE ToDayJalali IS NULL
    WITH (ONLINE = ON, MAXDOP = 2);
PRINT 'IX_Clients_BankReceipt_BillId created.';
