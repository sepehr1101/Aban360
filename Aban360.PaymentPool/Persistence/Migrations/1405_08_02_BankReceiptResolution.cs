using FluentMigrator;

namespace Aban360.PaymentPool.Persistence.Migrations;

[Migration(1405080204)]
public sealed class BankReceiptResolutionDesign : Migration
{
    public override void Up()
    {
        Execute.Sql("""
            ALTER TABLE PaymentPool.BankReceiptDiscrepancy ADD
                AttachmentBase64 varchar(max) NULL, AttachmentContentType varchar(10) NULL;
            """);
        Execute.Sql("""
            ALTER TABLE PaymentPool.BankReceiptDiscrepancy ADD CONSTRAINT CK_BankReceiptDiscrepancy_Attachment
            CHECK ((AttachmentBase64 IS NULL AND AttachmentContentType IS NULL) OR
                (Description IS NOT NULL AND AttachmentBase64 IS NOT NULL AND AttachmentContentType IS NOT NULL
                 AND AttachmentContentType IN ('image/jpeg','image/png') AND DATALENGTH(AttachmentBase64) BETWEEN 4 AND 6990508 AND DATALENGTH(AttachmentBase64) % 4 = 0));
            """);
        Execute.Sql("""
            CREATE OR ALTER TRIGGER PaymentPool.TR_BankReceiptDiscrepancy_ImmutableDescription
            ON PaymentPool.BankReceiptDiscrepancy AFTER UPDATE, DELETE AS
            BEGIN
                SET NOCOUNT ON;
                IF EXISTS (SELECT 1 FROM deleted WHERE Description IS NOT NULL)
                   AND (UPDATE(Description) OR UPDATE(DescribedBy) OR UPDATE(DescribedAt)
                        OR UPDATE(AttachmentBase64) OR UPDATE(AttachmentContentType) OR NOT EXISTS (SELECT 1 FROM inserted))
                    THROW 51001, N'شرح و تصویر تعیین تکلیف قابل تغییر یا حذف نیستند.', 1;
            END;
            """);
    }

    public override void Down()
    {
        Execute.Sql("""
            IF EXISTS (SELECT 1 FROM PaymentPool.BankReceiptDiscrepancy WHERE AttachmentBase64 IS NOT NULL)
                THROW 51014, N'Cannot remove stored discrepancy attachments.', 1;
            """);
        Execute.Sql("""
            CREATE OR ALTER TRIGGER PaymentPool.TR_BankReceiptDiscrepancy_ImmutableDescription
            ON PaymentPool.BankReceiptDiscrepancy AFTER UPDATE, DELETE AS
            BEGIN
                SET NOCOUNT ON;
                IF EXISTS (SELECT 1 FROM deleted WHERE Description IS NOT NULL)
                   AND (UPDATE(Description) OR UPDATE(DescribedBy) OR UPDATE(DescribedAt) OR NOT EXISTS (SELECT 1 FROM inserted))
                    THROW 51001, N'شرح مغایرت قابل تغییر یا حذف نیست.', 1;
            END;
            """);
        Execute.Sql("""
            ALTER TABLE PaymentPool.BankReceiptDiscrepancy DROP CONSTRAINT CK_BankReceiptDiscrepancy_Attachment;
            ALTER TABLE PaymentPool.BankReceiptDiscrepancy DROP COLUMN AttachmentBase64, AttachmentContentType;
            """);
    }
}
