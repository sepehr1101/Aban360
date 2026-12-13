using FluentMigrator;

namespace Aban360.SystemPool.Persistence.Migrations;

[Migration(14050918)]
public sealed class _1405_09_18_BillIssuanceSettings : Migration
{
    public override void Up()
    {
        const string resourceName = "Aban360.SystemPool.Persistence.Scripts.1405_09_18_BillIssuanceSettings.sql";
        using Stream script = typeof(_1405_09_18_BillIssuanceSettings).Assembly.GetManifestResourceStream(resourceName)
            ?? throw new InvalidOperationException($"SystemPool migration SQL resource was not found: {resourceName}");
        using StreamReader reader = new(script);
        Execute.Sql(reader.ReadToEnd());
    }

    public override void Down()
    {
        Delete.Table("BillIssuanceSettingsHistory").InSchema("SystemPool");
        Delete.Table("BillIssuanceSettings").InSchema("SystemPool");
    }
}
