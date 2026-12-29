using FluentMigrator;

namespace Aban360.PaymentPool.Persistence.Migrations
{
    [Migration(1405080203)]
    public sealed class BankReceiptRejectedRetryDesign : Migration
    {
        public override void Up()
        {
            // Rejected = 4. Keep the unique key for all other non-deleted files.
            Execute.Sql(@"
                DROP INDEX IF EXISTS UX_BankReceiptImport_ActiveFileHash ON [PaymentPool].[BankReceiptImport];
                CREATE UNIQUE INDEX UX_BankReceiptImport_ActiveFileHash
                    ON [PaymentPool].[BankReceiptImport](FileHash) WHERE IsDeleted=0 AND Status<>4;");
        }

        public override void Down()
        {
            Execute.Sql(@"
                IF EXISTS (SELECT FileHash FROM [PaymentPool].[BankReceiptImport] WHERE IsDeleted=0 GROUP BY FileHash HAVING COUNT(*)>1)
                    THROW 51002, N'Cannot restore the old unique index while rejected retry history exists.', 1;
                DROP INDEX IF EXISTS UX_BankReceiptImport_ActiveFileHash ON [PaymentPool].[BankReceiptImport];
                CREATE UNIQUE INDEX UX_BankReceiptImport_ActiveFileHash
                    ON [PaymentPool].[BankReceiptImport](FileHash) WHERE IsDeleted=0;");
        }
    }
}
