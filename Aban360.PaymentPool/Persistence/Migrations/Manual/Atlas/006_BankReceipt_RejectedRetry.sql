SET XACT_ABORT ON;
IF DB_NAME() <> N'Atlas' THROW 51010, N'Atlas required.', 1;

BEGIN TRY
    BEGIN TRANSACTION;
    -- Rejected = 4. Preserve rejected history; all other active file hashes remain unique.
    DROP INDEX IF EXISTS UX_BankReceiptImport_ActiveFileHash ON PaymentPool.BankReceiptImport;
    CREATE UNIQUE INDEX UX_BankReceiptImport_ActiveFileHash ON PaymentPool.BankReceiptImport(FileHash)
        WHERE IsDeleted=0 AND Status<>4;
    COMMIT TRANSACTION;
END TRY
BEGIN CATCH
    IF @@TRANCOUNT > 0 ROLLBACK TRANSACTION;
    THROW;
END CATCH;
