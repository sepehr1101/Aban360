USE [Db70];
GO

SET XACT_ABORT ON;

BEGIN TRANSACTION;

IF COL_LENGTH(N'dbo.ReturnCause', N'IsPositiveConsumption') IS NULL
BEGIN
    ALTER TABLE dbo.ReturnCause
        ADD IsPositiveConsumption bit NOT NULL
            CONSTRAINT DF_ReturnCause_IsPositiveConsumption DEFAULT (1) WITH VALUES;

    -- Compile the update after SQL Server has added the column.
    EXEC sys.sp_executesql N'
        UPDATE dbo.ReturnCause
        SET IsPositiveConsumption = 0
        WHERE Id IN (3, 5, 6);';
END;

COMMIT TRANSACTION;
