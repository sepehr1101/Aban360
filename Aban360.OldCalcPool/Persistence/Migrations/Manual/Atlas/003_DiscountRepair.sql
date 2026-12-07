USE [Atlas];
GO

IF OBJECT_ID('dbo.DiscountRepairRun', 'U') IS NULL
BEGIN
    CREATE TABLE dbo.DiscountRepairRun
    (
        Id uniqueidentifier NOT NULL PRIMARY KEY,
        RequestedBy uniqueidentifier NOT NULL,
        FromDate char(10) NOT NULL,
        ToDate char(10) NOT NULL,
        ZoneId int NULL,
        Status varchar(24) NOT NULL,
        CreatedAt datetime2(0) NOT NULL DEFAULT SYSUTCDATETIME(),
        ApprovedAt datetime2(0) NULL
    );
END;

IF OBJECT_ID('dbo.DiscountRepairDatabase', 'U') IS NULL
BEGIN
    CREATE TABLE dbo.DiscountRepairDatabase
    (
        RunId uniqueidentifier NOT NULL REFERENCES dbo.DiscountRepairRun(Id),
        DatabaseName sysname NOT NULL,
        Reason varchar(50) NULL,
        PRIMARY KEY (RunId, DatabaseName)
    );
END;

IF OBJECT_ID('dbo.DiscountRepairItem', 'U') IS NULL
BEGIN
    CREATE TABLE dbo.DiscountRepairItem
    (
        Id bigint IDENTITY NOT NULL PRIMARY KEY,
        RunId uniqueidentifier NOT NULL,
        DatabaseName sysname NOT NULL,
        ZoneId int NOT NULL,
        CustomerNumber int NOT NULL,
        BillId varchar(30) NOT NULL,
        PaymentId varchar(30) NOT NULL,
        RegisterDate char(10) NOT NULL,
        OriginalTotal decimal(28, 12) NOT NULL,
        CalculatedTotal decimal(28, 12) NULL,
        AmountsJson nvarchar(500) NULL,
        Status varchar(24) NOT NULL,
        Reason varchar(50) NULL,
        CONSTRAINT FK_DiscountRepairItem_Database FOREIGN KEY (RunId, DatabaseName)
            REFERENCES dbo.DiscountRepairDatabase (RunId, DatabaseName)
    );

    CREATE INDEX IX_DiscountRepairItem_RunId_Id ON dbo.DiscountRepairItem (RunId, Id);
END;
