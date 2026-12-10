using FluentMigrator;

namespace Aban360.SystemPool.Persistence.Migrations;

[Migration(14050918)]
public sealed class _1405_09_18_BillIssuanceSettings : Migration
{
    public override void Up() => Execute.EmbeddedScript("1405_09_18_BillIssuanceSettings.sql");

    public override void Down()
    {
        Delete.Table("BillIssuanceSettingsHistory").InSchema("SystemPool");
        Delete.Table("BillIssuanceSettings").InSchema("SystemPool");
    }
}
