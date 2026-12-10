SET XACT_ABORT ON;
BEGIN TRANSACTION;

IF SCHEMA_ID(N'SystemPool') IS NULL
    EXEC(N'CREATE SCHEMA [SystemPool] AUTHORIZATION dbo;');

IF OBJECT_ID(N'SystemPool.BillIssuanceSettings', N'U') IS NULL
BEGIN
    CREATE TABLE [SystemPool].BillIssuanceSettings
    (
        Id tinyint NOT NULL CONSTRAINT PK_BillIssuanceSettings PRIMARY KEY,
        EnableSingle bit NOT NULL,
        EnableBatch bit NOT NULL,
        CONSTRAINT CK_BillIssuanceSettings_SingleRow CHECK (Id = 1)
    );

    IF OBJECT_ID(N'CustomerWarehouse.dbo.BillIssuanceSettings', N'U') IS NOT NULL
    BEGIN
        EXEC(N'INSERT INTO [SystemPool].BillIssuanceSettings (Id, EnableSingle, EnableBatch)
               SELECT Id, EnableSingle, EnableBatch
               FROM CustomerWarehouse.dbo.BillIssuanceSettings WHERE Id = 1;');
    END;

    IF NOT EXISTS (SELECT 1 FROM [SystemPool].BillIssuanceSettings WHERE Id = 1)
        INSERT INTO [SystemPool].BillIssuanceSettings (Id, EnableSingle, EnableBatch) VALUES (1, 1, 1);
END;

IF OBJECT_ID(N'SystemPool.BillIssuanceSettingsHistory', N'U') IS NULL
BEGIN
    CREATE TABLE [SystemPool].BillIssuanceSettingsHistory
    (
        Id bigint IDENTITY NOT NULL CONSTRAINT PK_BillIssuanceSettingsHistory PRIMARY KEY,
        PreviousEnableSingle bit NOT NULL,
        PreviousEnableBatch bit NOT NULL,
        EnableSingle bit NOT NULL,
        EnableBatch bit NOT NULL,
        ChangedBy uniqueidentifier NOT NULL,
        ChangedAtUtc datetime2(7) NOT NULL
    );

    IF OBJECT_ID(N'CustomerWarehouse.dbo.BillIssuanceSettingsHistory', N'U') IS NOT NULL
    BEGIN
        EXEC(N'SET IDENTITY_INSERT [SystemPool].BillIssuanceSettingsHistory ON;
               INSERT INTO [SystemPool].BillIssuanceSettingsHistory
                   (Id, PreviousEnableSingle, PreviousEnableBatch, EnableSingle, EnableBatch, ChangedBy, ChangedAtUtc)
               SELECT Id, PreviousEnableSingle, PreviousEnableBatch, EnableSingle, EnableBatch, ChangedBy, ChangedAtUtc
               FROM CustomerWarehouse.dbo.BillIssuanceSettingsHistory;
               SET IDENTITY_INSERT [SystemPool].BillIssuanceSettingsHistory OFF;');
    END;
END;

COMMIT TRANSACTION;
