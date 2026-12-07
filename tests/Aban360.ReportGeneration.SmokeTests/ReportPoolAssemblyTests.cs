using System.Reflection;
using Aban360.Api.Cronjobs;
using Aban360.Common.Caching;
using Aban360.Common.Db.Extensions;
using Aban360.ReportPool;
using Aban360.ReportPool.Application.Features.Dashboard.Validations;
using Aban360.ReportPool.Application.Features.WaterInvoice.Handler.Contracts;
using Aban360.ReportPool.Domain.Features.DynamicGenerator.Dto.Commands;
using Aban360.ReportPool.Domain.Features.DynamicGenerator.Entities;
using Aban360.ReportPool.Domain.Features.FlatReports.Dto.Commands;
using Aban360.ReportPool.Extensions;
using Aban360.ReportPool.GatewayAdhoc.Features.ConsumersInfo.Contracts;
using Aban360.ReportPool.Infrastructure.Features.Geo;
using Aban360.ReportPool.Persistence.Contexts.Implementations;
using Aban360.ReportPool.Persistence.Features.WaterInvoice.Contracts;
using Aban360.ReportPool.Persistence.Migrations;
using AutoMapper;
using FluentMigrator;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

public sealed class ReportPoolAssemblyTests
{
    [Fact]
    public void MergedRegistrationKeepsOneScopedImplementationForEachLayer()
    {
        ServiceCollection services = new();
        services.AddReportPoolInjections();

        Assembly assembly = typeof(ReportPoolContext).Assembly;
        Assert.Equal("Aban360.ReportPool", assembly.GetName().Name);
        foreach (Type contract in new[]
        {
            typeof(IBillLatestListGetHandler), typeof(IBillQueryService),
            typeof(IZoneAddHoc), typeof(IMapService)
        })
        {
            Assert.Same(assembly, contract.Assembly);
            ServiceDescriptor descriptor = Assert.Single(services, service => service.ServiceType == contract);
            Assert.Equal(ServiceLifetime.Scoped, descriptor.Lifetime);
            Assert.Same(assembly, descriptor.ImplementationType!.Assembly);
        }

        Assert.Contains(services, service => service.ImplementationType == typeof(TileScriptInputValidator));
        Assert.Equal(ServiceLifetime.Singleton, Assert.Single(
            services, service => service.ServiceType == typeof(IQueryCache)).Lifetime);

        using ServiceProvider provider = services.BuildServiceProvider();
        IMapper mapper = provider.GetRequiredService<IMapper>();
        DynamicReport report = mapper.Map<DynamicReport>(new DynamicReportCreateDto { Name = "Report", Version = 3 });
        Assert.Equal("Report", report.Name);
        Assert.Equal(3, report.Version);
    }

    [Fact]
    public void MigrationAndSeedAreAvailableFromTheMergedAssembly()
    {
        Assembly assembly = typeof(ReportPoolContext).Assembly;
        Assert.Same(assembly, typeof(DbInitialDesing).Assembly);
        Assert.Equal(14040120L, typeof(DbInitialDesing).GetCustomAttribute<MigrationAttribute>()!.Version);
        MethodInfo migrationAssemblies = typeof(MigrationRunner).GetMethod(
            "GetMigrationAssemblies", BindingFlags.Static | BindingFlags.NonPublic)!;
        Assert.Contains(assembly, Assert.IsType<Assembly[]>(migrationAssemblies.Invoke(null, null)));

        string seedPath = Path.Combine(AppContext.BaseDirectory, "DbSeeder", "DataScript", "TileScript.sql");
        Assert.True(File.Exists(seedPath), $"Missing report seed at {seedPath}");
        Assert.True(new FileInfo(seedPath).Length > 0);
    }

    [Fact]
    public void QueuedJobsAndStoredReportsCanResolveLegacyTypeNames()
    {
        Type dto = typeof(ServerReportsCreateDto);
        string legacyParameter = dto.FullName + ", Aban360.ReportPool.Domain";
        Assert.Equal(dto, Hangfire.Common.TypeHelper.DefaultTypeResolver(
            ReportPoolAssemblyNames.MapLegacyTypeName(legacyParameter)));

        Type rows = typeof(List<ServerReportsCreateDto>);
        string legacyGenericName = rows.FullName!.Replace(", Aban360.ReportPool,", ", Aban360.ReportPool.Domain,");
        Assert.NotEqual(rows.FullName, legacyGenericName);
        MethodInfo resolveReportType = typeof(IReportGenerator).Assembly.GetType("Aban360.Api.Cronjobs.ReportGenerator", true)!
            .GetMethod("ResolveReportType", BindingFlags.Static | BindingFlags.NonPublic)!;
        Assert.Equal(rows, resolveReportType.Invoke(null, [legacyGenericName]));
    }
}
