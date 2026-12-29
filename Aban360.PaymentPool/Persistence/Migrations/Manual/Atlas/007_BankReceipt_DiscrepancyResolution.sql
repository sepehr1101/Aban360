use Atlas

SET XACT_ABORT ON;
IF DB_NAME() <> N'Atlas' THROW 51010, N'Atlas required.', 1;

BEGIN TRY
    BEGIN TRANSACTION;
    IF COL_LENGTH(N'PaymentPool.BankReceiptDiscrepancy', N'AttachmentBase64') IS NULL
        ALTER TABLE PaymentPool.BankReceiptDiscrepancy ADD AttachmentBase64 varchar(max) NULL;
    IF COL_LENGTH(N'PaymentPool.BankReceiptDiscrepancy', N'AttachmentContentType') IS NULL
        ALTER TABLE PaymentPool.BankReceiptDiscrepancy ADD AttachmentContentType varchar(10) NULL;

    IF NOT EXISTS (SELECT 1 FROM sys.check_constraints WHERE parent_object_id = OBJECT_ID(N'PaymentPool.BankReceiptDiscrepancy') AND name = N'CK_BankReceiptDiscrepancy_Attachment')
        EXEC(N'ALTER TABLE PaymentPool.BankReceiptDiscrepancy ADD CONSTRAINT CK_BankReceiptDiscrepancy_Attachment
            CHECK ((AttachmentBase64 IS NULL AND AttachmentContentType IS NULL) OR
                (Description IS NOT NULL AND AttachmentBase64 IS NOT NULL AND AttachmentContentType IS NOT NULL
                 AND AttachmentContentType IN (''image/jpeg'',''image/png'') AND DATALENGTH(AttachmentBase64) BETWEEN 4 AND 6990508 AND DATALENGTH(AttachmentBase64) % 4 = 0));');

    EXEC(N'CREATE OR ALTER TRIGGER PaymentPool.TR_BankReceiptDiscrepancy_ImmutableDescription
        ON PaymentPool.BankReceiptDiscrepancy AFTER UPDATE, DELETE AS
        BEGIN
            SET NOCOUNT ON;
            IF EXISTS (SELECT 1 FROM deleted WHERE Description IS NOT NULL)
               AND (UPDATE(Description) OR UPDATE(DescribedBy) OR UPDATE(DescribedAt)
                    OR UPDATE(AttachmentBase64) OR UPDATE(AttachmentContentType) OR NOT EXISTS (SELECT 1 FROM inserted))
                THROW 51001, N''شرح و تصویر تعیین تکلیف قابل تغییر یا حذف نیستند.'', 1;
        END;');
    COMMIT TRANSACTION;
END TRY
BEGIN CATCH
    IF @@TRANCOUNT > 0 ROLLBACK TRANSACTION;
    THROW;
END CATCH;
