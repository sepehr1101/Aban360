USE [Atlas];
GO

SET XACT_ABORT ON;
BEGIN TRANSACTION;

IF SCHEMA_ID(N'Reading') IS NULL
    EXEC(N'CREATE SCHEMA [Reading] AUTHORIZATION [dbo];');

IF OBJECT_ID(N'Reading.Traverse', N'U') IS NULL
BEGIN
    CREATE TABLE [Reading].[Traverse]
    (
        [Id] int IDENTITY(1,1) NOT NULL CONSTRAINT [PK_Reading_Traverse] PRIMARY KEY,
        [Title] nvarchar(200) NOT NULL,
        [Definition] nvarchar(max) NOT NULL,
        [CreatedBy] uniqueidentifier NOT NULL,
        [CreatedAt] datetime2(3) NOT NULL
            CONSTRAINT [DF_Reading_Traverse_CreatedAt] DEFAULT SYSUTCDATETIME(),
        [DeletedAt] datetime2(3) NULL,
        [DeletedBy] uniqueidentifier NULL,
        CONSTRAINT [CK_Reading_Traverse_Definition] CHECK (ISJSON([Definition]) = 1),
        CONSTRAINT [CK_Reading_Traverse_DeleteAudit] CHECK
        (
            ([DeletedAt] IS NULL AND [DeletedBy] IS NULL)
            OR ([DeletedAt] IS NOT NULL AND [DeletedBy] IS NOT NULL)
        )
    );
END;

IF OBJECT_ID(N'Reading.TraverseZone', N'U') IS NULL
BEGIN
    CREATE TABLE [Reading].[TraverseZone]
    (
        [Id] int IDENTITY(1,1) NOT NULL CONSTRAINT [PK_Reading_TraverseZone] PRIMARY KEY,
        [TraverseId] int NOT NULL,
        [ZoneId] int NOT NULL,
        [ZoneTitle] nvarchar(200) NOT NULL,
        CONSTRAINT [FK_Reading_TraverseZone_Traverse] FOREIGN KEY ([TraverseId])
            REFERENCES [Reading].[Traverse] ([Id]),
        CONSTRAINT [UQ_Reading_TraverseZone_TraverseId_ZoneId] UNIQUE ([TraverseId], [ZoneId])
    );
END;

COMMIT TRANSACTION;
GO
