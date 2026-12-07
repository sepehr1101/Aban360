USE [CustomerWarehouse];
GO

SET XACT_ABORT ON;
BEGIN TRANSACTION;

IF COL_LENGTH(N'dbo.MeterLife', N'DomesticCount') IS NULL
    ALTER TABLE dbo.MeterLife ADD DomesticCount int NULL;

IF COL_LENGTH(N'dbo.MeterLife', N'CommercialCount') IS NULL
    ALTER TABLE dbo.MeterLife ADD CommercialCount int NULL;

IF COL_LENGTH(N'dbo.MeterLife', N'OtherCount') IS NULL
    ALTER TABLE dbo.MeterLife ADD OtherCount int NULL;

IF COL_LENGTH(N'dbo.MeterLife', N'ContractualCapacity') IS NULL
    ALTER TABLE dbo.MeterLife ADD ContractualCapacity int NULL;

COMMIT TRANSACTION;
GO
