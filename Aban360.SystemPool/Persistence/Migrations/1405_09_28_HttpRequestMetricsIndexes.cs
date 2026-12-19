using FluentMigrator;

namespace Aban360.SystemPool.Persistence.Migrations;

[Migration(14050928)]
public sealed class _1405_09_28_HttpRequestMetricsIndexes : Migration
{
    public override void Up()
    {
        const string resourceName = "Aban360.SystemPool.Persistence.Scripts.1405_09_28_HttpRequestMetricsIndexes.sql";
        using Stream script = typeof(_1405_09_28_HttpRequestMetricsIndexes).Assembly.GetManifestResourceStream(resourceName)
            ?? throw new InvalidOperationException($"SystemPool migration SQL resource was not found: {resourceName}");
        using StreamReader reader = new(script);
        Execute.Sql(reader.ReadToEnd());
    }

    public override void Down()
    {
        Execute.Sql("DROP INDEX IF EXISTS IX_HttpRequestMetrics_UserId_TimeStamp ON dbo.HttpRequestMetrics;");
        Execute.Sql("DROP INDEX IF EXISTS IX_HttpRequestMetrics_TimeStamp_Stats ON dbo.HttpRequestMetrics;");
    }
}
