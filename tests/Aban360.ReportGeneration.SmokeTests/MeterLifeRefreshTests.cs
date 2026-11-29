using System.Data;
using System.Reflection;
using Aban360.Common.BaseEntities;
using Aban360.ReportPool.Application.Features.BuiltsIns.ServiceLinkTransactions.Handlers.Contracts;
using Aban360.ReportPool.Domain.Features.BuiltIns.ServiceLinkTransaction.Inputs;
using Aban360.ReportPool.Domain.Features.BuiltIns.ServiceLinkTransaction.Outputs;
using Aban360.ReportPool.Persistence.Features.BuiltIns.ServiceLinkTransactions.Contracts;
using Xunit;

public sealed class MeterLifeRefreshTests
{
    [Theory]
    [InlineData(2, 3, 4, 125)]
    [InlineData(0, null, 0, null)]
    public async Task RefreshPreservesClientValuesInBulkCopyRows(
        int? domestic, int? commercial, int? other, int? capacity)
    {
        MeterLifeCalculationOutputDto client = new()
        {
            BillId = "123456789",
            WaterInstallationDateJalali = "1390/01/01",
            LatestChangeDateJalali = "1400/01/01",
            DomesticCount = domestic,
            CommercialCount = commercial,
            OtherCount = other,
            ContractualCapacity = capacity
        };
        RecordingMeterLifeService service = new(client);
        Type handlerType = typeof(IMeterLifeInsertHandler).Assembly.GetTypes()
            .Single(type => type.Name == "MeterLifeInsertHandler");
        IMeterLifeInsertHandler handler = (IMeterLifeInsertHandler)Activator.CreateInstance(handlerType, service)!;

        await handler.Handle(CancellationToken.None);

        MeterLifeCalculationOutputDto calculated = Assert.Single(service.Replacement);
        Assert.True(calculated.LifeInDay > 0);
        Type serviceType = typeof(IMeterLifeService).Assembly.GetTypes()
            .Single(type => type.Name == "MeterLifeService");
        MethodInfo getDataTable = serviceType.GetMethod("GetDataTable", BindingFlags.Static | BindingFlags.NonPublic)!;
        using DataTable table = (DataTable)getDataTable.Invoke(null, [service.Replacement])!;
        DataRow row = Assert.Single(table.Rows.Cast<DataRow>());
        Assert.Equal(client.BillId, row.Field<string>("BillId"));
        Assert.Equal(calculated.LifeInDay, row.Field<int>("LifeInDay"));
        Assert.Equal(domestic, row.Field<int?>("DomesticCount"));
        Assert.Equal(commercial, row.Field<int?>("CommercialCount"));
        Assert.Equal(other, row.Field<int?>("OtherCount"));
        Assert.Equal(capacity, row.Field<int?>("ContractualCapacity"));
    }

    private sealed class RecordingMeterLifeService(MeterLifeCalculationOutputDto client) : IMeterLifeService
    {
        public MeterLifeCalculationOutputDto[] Replacement { get; private set; } = [];

        public Task<IEnumerable<MeterLifeCalculationOutputDto>> GetFromClient() =>
            Task.FromResult<IEnumerable<MeterLifeCalculationOutputDto>>([client]);

        public Task ReplaceAll(IEnumerable<MeterLifeCalculationOutputDto> input)
        {
            Replacement = input.ToArray();
            return Task.CompletedTask;
        }

        public Task<ReportOutput<MeterLifeHeaderOutputDto, MeterLifeDataOutputDto>> Get(MeterLifeInputDto input) =>
            throw new NotSupportedException();

        public Task<ReportOutput<MeterLifeSummaryHeaderOutputDto, MeterLifeSummaryDataOutputDto>> GetSummary(MeterLifeInputDto input) =>
            throw new NotSupportedException();
    }
}
