-- Run before deploying the application. Safe to rerun; existing records are unchanged.
-- Atlas retains the selected cause until final confirmation; regional databases are unchanged.
SET XACT_ABORT ON;
BEGIN TRY
    BEGIN TRANSACTION;

    IF OBJECT_ID(N'Atlas.dbo.AutoBack', N'U') IS NULL
        THROW 50001, 'Atlas.dbo.AutoBack was not found.', 1;
    IF OBJECT_ID(N'CustomerWarehouse.dbo.Bills', N'U') IS NULL
        THROW 50002, 'CustomerWarehouse.dbo.Bills was not found.', 1;

    IF COL_LENGTH(N'Atlas.dbo.AutoBack', N'ModifyCauseId') IS NULL
        ALTER TABLE [Atlas].dbo.AutoBack ADD ModifyCauseId int NULL
            CONSTRAINT DF_AutoBack_ModifyCauseId DEFAULT (NULL);
    IF COL_LENGTH(N'Atlas.dbo.AutoBack', N'ModifyCauseTitle') IS NULL
        ALTER TABLE [Atlas].dbo.AutoBack ADD ModifyCauseTitle nvarchar(255) NULL
            CONSTRAINT DF_AutoBack_ModifyCauseTitle DEFAULT (NULL);

    IF COL_LENGTH(N'CustomerWarehouse.dbo.Bills', N'ModifyCauseId') IS NULL
        ALTER TABLE [CustomerWarehouse].dbo.Bills ADD ModifyCauseId int NULL
            CONSTRAINT DF_Bills_ModifyCauseId DEFAULT (NULL);
    IF COL_LENGTH(N'CustomerWarehouse.dbo.Bills', N'ModifyCauseTitle') IS NULL
        ALTER TABLE [CustomerWarehouse].dbo.Bills ADD ModifyCauseTitle nvarchar(255) NULL
            CONSTRAINT DF_Bills_ModifyCauseTitle DEFAULT (NULL);

    COMMIT TRANSACTION;
END TRY
BEGIN CATCH
    IF XACT_STATE() <> 0 ROLLBACK TRANSACTION;
    THROW;
END CATCH;
