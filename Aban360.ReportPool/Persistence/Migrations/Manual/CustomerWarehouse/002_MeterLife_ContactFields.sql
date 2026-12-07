USE [CustomerWarehouse];
GO

SET XACT_ABORT ON;
BEGIN TRANSACTION;

IF COL_LENGTH(N'dbo.MeterLife', N'Address') IS NULL
    ALTER TABLE dbo.MeterLife ADD Address nvarchar(max) NULL;

IF COL_LENGTH(N'dbo.MeterLife', N'ReadingNumber') IS NULL
    ALTER TABLE dbo.MeterLife ADD ReadingNumber nvarchar(50) NULL;

IF COL_LENGTH(N'dbo.MeterLife', N'MobileNumber') IS NULL
    ALTER TABLE dbo.MeterLife ADD MobileNumber nvarchar(50) NULL;

IF COL_LENGTH(N'dbo.MeterLife', N'PhoneNumber') IS NULL
    ALTER TABLE dbo.MeterLife ADD PhoneNumber nvarchar(50) NULL;

COMMIT TRANSACTION;
GO
