using Aban360.Common.Caching;
using Aban360.Common.Reporting;
using Aban360.ReportPool.Application.Extensions;
using Aban360.ReportPool.Application.Features.BuiltsIns.PaymentTransacionts.Handlers.Contracts;
using Aban360.ReportPool.Application.Features.BuiltsIns.PaymentTransacionts.Validations;
using Aban360.ReportPool.Domain.Constants;
using Aban360.ReportPool.Domain.Features.BuiltIns.PaymentsTransactions.Inputs;
using Aban360.ReportPool.Persistence.Features.BuiltIns.PaymentTransactions.Contracts;
using FluentValidation;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using System.Reflection;
using Xunit;

public sealed class ReportCachePolicyTests
{
    [Theory]
    [InlineData(ReportCategory.Statistical, 15)]
    [InlineData(ReportCategory.Financial, 2)]
    [InlineData(ReportCategory.Management, 10)]
    [InlineData(ReportCategory.Performance, 5)]
    [InlineData(ReportCategory.Historical, 60)]
    [InlineData(ReportCategory.Operational, 0)]
    public void DefaultCategoryDurations(ReportCategory category, int minutes)
    {
        Assert.Equal(minutes, new ReportCacheOptions().ExpirationMinutes[category]);
    }

    [Fact]
    public void ClassAndMethodMetadataWithExplicitOverrides()
    {
        using ServiceProvider provider = CreateProvider();
        ReportCachePolicy policy = provider.GetRequiredService<ReportCachePolicy>();
        Assert.Equal(TimeSpan.FromMinutes(2), policy.GetExpiration(typeof(FinancialReport)));
        Assert.Equal(TimeSpan.FromMinutes(2), policy.GetExpiration(Method(nameof(FinancialReport.Default))));
        Assert.Equal(TimeSpan.FromMinutes(60), policy.GetExpiration(Method(nameof(FinancialReport.Historical))));
        Assert.Equal(TimeSpan.FromMinutes(3), policy.GetExpiration(Method(nameof(FinancialReport.Custom))));
        Assert.Equal(TimeSpan.Zero, policy.GetExpiration(Method(nameof(FinancialReport.Uncached))));
        Assert.Equal(TimeSpan.Zero, policy.GetExpiration(typeof(UnclassifiedReport)));
        Assert.Equal(TimeSpan.Zero, policy.GetExpiration(typeof(OperationalReport)));
        Assert.Equal(TimeSpan.Zero, policy.GetExpiration(typeof(InvalidReport)));
    }

    [Fact]
    public async Task ConfigChangesAndUnclassifiedReportsDoNotReuseOldResults()
    {
        IConfigurationRoot configuration = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["ReportCache:ExpirationMinutes:Financial"] = "4"
        }).Build();
        using ServiceProvider provider = CreateProvider(configuration);
        ReportCachePolicy policy = provider.GetRequiredService<ReportCachePolicy>();
        ReportQueryCache cache = provider.GetRequiredService<ReportQueryCache>();
        Assert.Equal(TimeSpan.FromMinutes(4), policy.GetExpiration(typeof(FinancialReport)));
        Assert.Equal(TimeSpan.FromMinutes(60), policy.GetExpiration(Method(nameof(FinancialReport.Historical))));

        int calls = 0;
        Task<int> Compute(int input, CancellationToken token) => Task.FromResult(++calls);
        Task<int> Read(MemberInfo report) => cache.GetOrCreateAsync(report, 1, Compute, CancellationToken.None);

        Assert.Equal(1, await Read(typeof(FinancialReport)));
        Assert.Equal(1, await Read(typeof(FinancialReport)));
        Assert.Equal(2, await Read(typeof(UnclassifiedReport)));
        Assert.Equal(3, await Read(typeof(UnclassifiedReport)));
        Assert.Equal(4, await Read(typeof(OperationalReport)));
        Assert.Equal(5, await Read(typeof(OperationalReport)));
        Assert.Equal(6, await Read(Method(nameof(FinancialReport.Default))));
        Assert.Equal(7, await Read(Method(nameof(FinancialReport.Historical))));
        Assert.Equal(6, await Read(Method(nameof(FinancialReport.Default))));

        configuration["ReportCache:ExpirationMinutes:Financial"] = "1";
        configuration.Reload();
        Assert.Equal(TimeSpan.FromMinutes(1), policy.GetExpiration(typeof(FinancialReport)));
        Assert.Equal(8, await Read(typeof(FinancialReport)));
        Assert.Equal(8, await Read(typeof(FinancialReport)));

        configuration["ReportCache:Enabled"] = "false";
        configuration.Reload();
        Assert.Equal(TimeSpan.Zero, policy.GetExpiration(Method(nameof(FinancialReport.Custom))));
        Assert.Equal(9, await Read(typeof(FinancialReport)));
        Assert.Equal(10, await Read(typeof(FinancialReport)));

        using CancellationTokenSource cancellation = new();
        cancellation.Cancel();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(async () =>
            await cache.GetOrCreateAsync(typeof(UnclassifiedReport), 1, Compute, cancellation.Token));
        Assert.Equal(10, calls);
    }

    [Fact]
    public async Task WaterReceivablesHandlerHonorsConfiguredCategoryPolicy()
    {
        IConfigurationRoot configuration = new ConfigurationBuilder().AddInMemoryCollection().Build();
        FakeQueries queries = new();
        ServiceCollection services = new();
        services.AddReportPoolApplicationInjections();
        services.Configure<ReportCacheOptions>(configuration.GetSection(ReportCacheOptions.SectionName));
        services.AddSingleton<IWaterReceivablesQueryService>(queries);
        services.AddSingleton<IValidator<WaterReceivablesInputDto>>(new WaterReceivablesValidator());
        using ServiceProvider provider = services.BuildServiceProvider(validateScopes: true);
        using IServiceScope scope = provider.CreateScope();
        IWaterReceivablesHandler handler = scope.ServiceProvider.GetRequiredService<IWaterReceivablesHandler>();
        Assert.Equal(ReportCategory.Financial, handler.GetType().GetCustomAttribute<ReportCategoryAttribute>()!.Category);

        WaterReceivablesInputDto input = new()
        {
            GroupBy = WaterReceivablesGroupingEnum.Usage,
            FromDateJalali = "1405/01/01",
            ToDateJalali = "1405/03/31"
        };
        await handler.Handle(input, CancellationToken.None);
        await handler.Handle(input, CancellationToken.None);
        Assert.Equal(4, queries.Calls.Count);

        configuration["ReportCache:ExpirationMinutes:Financial"] = "0";
        configuration.Reload();
        await handler.Handle(input, CancellationToken.None);
        await handler.Handle(input, CancellationToken.None);
        Assert.Equal(12, queries.Calls.Count);
    }

    private static ServiceProvider CreateProvider(IConfiguration? configuration = null)
    {
        ServiceCollection services = new();
        services.AddReportPoolApplicationInjections();
        if (configuration is not null)
            services.Configure<ReportCacheOptions>(configuration.GetSection(ReportCacheOptions.SectionName));
        return services.BuildServiceProvider(validateScopes: true);
    }

    private static MethodInfo Method(string name) => typeof(FinancialReport).GetMethod(name)!;

    [ReportCategory(ReportCategory.Financial)]
    private sealed class FinancialReport
    {
        public void Default() { }

        [ReportCategory(ReportCategory.Historical)]
        public void Historical() { }

        [ReportCategory(ReportCategory.Financial, CacheMinutes = 3)]
        public void Custom() { }

        [ReportCategory(ReportCategory.Financial, CacheMinutes = 0)]
        public void Uncached() { }
    }

    private sealed class UnclassifiedReport { }

    [ReportCategory(ReportCategory.Operational)]
    private sealed class OperationalReport { }

    [ReportCategory((ReportCategory)999)]
    private sealed class InvalidReport { }
}
