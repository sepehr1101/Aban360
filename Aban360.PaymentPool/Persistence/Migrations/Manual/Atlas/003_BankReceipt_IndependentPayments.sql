SET XACT_ABORT ON;
IF DB_NAME() <> N'Atlas' THROW 51010, N'Atlas required.', 1;
BEGIN TRY
    BEGIN TRANSACTION;
    IF EXISTS (SELECT 1 FROM sys.columns WHERE object_id=OBJECT_ID(N'PaymentPool.Credit') AND name=N'InvoiceId' AND is_nullable=0)
        ALTER TABLE PaymentPool.Credit ALTER COLUMN InvoiceId bigint NULL;
    IF EXISTS (SELECT 1 FROM sys.columns WHERE object_id=OBJECT_ID(N'PaymentPool.Credit') AND name=N'InvoiceInstallmentId' AND is_nullable=0)
        ALTER TABLE PaymentPool.Credit ALTER COLUMN InvoiceInstallmentId bigint NULL;
    IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE object_id=OBJECT_ID(N'PaymentPool.Credit') AND name=N'IX_Credit_BankReceiptRecent')
        CREATE INDEX IX_Credit_BankReceiptRecent ON PaymentPool.Credit(BillId, PaymentId, ValidFrom)
            INCLUDE (UploaderId, PaymentMethodId, ValidTo) WHERE ValidTo IS NULL;
    COMMIT TRANSACTION;
END TRY
BEGIN CATCH
    IF @@TRANCOUNT > 0 ROLLBACK TRANSACTION;
    THROW;
END CATCH;
