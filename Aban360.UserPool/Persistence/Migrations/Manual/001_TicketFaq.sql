-- Run in the SAME application database as UserPool.Ticket (DefaultConnection).
-- Safe to rerun. Does not modify any existing ticket table.
SET XACT_ABORT ON;
SET NOCOUNT ON;

IF OBJECT_ID(N'[UserPool].[Ticket]', N'U') IS NULL
    THROW 51040, 'Select the database containing UserPool.Ticket before running this script.', 1;

BEGIN TRY
    BEGIN TRANSACTION;

    IF OBJECT_ID(N'[UserPool].[TicketFaq]', N'U') IS NULL
    BEGIN
        CREATE TABLE [UserPool].[TicketFaq]
        (
            [Id] int IDENTITY(1,1) NOT NULL CONSTRAINT [PK_TicketFaq] PRIMARY KEY,
            [Question] nvarchar(500) NOT NULL,
            [Answer] nvarchar(max) NOT NULL,
            [SortOrder] int NOT NULL CONSTRAINT [DF_TicketFaq_SortOrder] DEFAULT (0),
            [IsActive] bit NOT NULL CONSTRAINT [DF_TicketFaq_IsActive] DEFAULT (1),
            [CreatedByUserId] uniqueidentifier NOT NULL,
            [CreatedAt] datetime2(7) NOT NULL CONSTRAINT [DF_TicketFaq_CreatedAt] DEFAULT (SYSUTCDATETIME()),
            [UpdatedByUserId] uniqueidentifier NOT NULL,
            [UpdatedAt] datetime2(7) NOT NULL CONSTRAINT [DF_TicketFaq_UpdatedAt] DEFAULT (SYSUTCDATETIME()),
            [DeletedAt] datetime2(7) NULL,
            CONSTRAINT [CK_TicketFaq_SortOrder] CHECK ([SortOrder] >= 0),
            CONSTRAINT [FK_TicketFaq_CreatedByUser] FOREIGN KEY ([CreatedByUserId]) REFERENCES [UserPool].[User]([Id]),
            CONSTRAINT [FK_TicketFaq_UpdatedByUser] FOREIGN KEY ([UpdatedByUserId]) REFERENCES [UserPool].[User]([Id])
        );

        CREATE INDEX [IX_TicketFaq_DeletedAt_IsActive_SortOrder_Id]
            ON [UserPool].[TicketFaq] ([DeletedAt], [IsActive], [SortOrder], [Id]);
    END;

    COMMIT TRANSACTION;
END TRY
BEGIN CATCH
    IF @@TRANCOUNT > 0 ROLLBACK TRANSACTION;
    THROW;
END CATCH;
