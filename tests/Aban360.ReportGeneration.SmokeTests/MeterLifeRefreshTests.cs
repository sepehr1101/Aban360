using System.Data;
using System.Reflection;
using System.Text.Json;
using Aban360.Api.Controllers.V1.ReportPool.BuiltIns.ServiceLinkTransactions;
using Aban360.Common.BaseEntities;
using Aban360.ReportPool.Application.Features.BuiltsIns.ServiceLinkTransactions.Handlers.Contracts;
using Aban360.ReportPool.Domain.Features.BuiltIns.ServiceLinkTransaction.Inputs;
using Aban360.ReportPool.Domain.Features.BuiltIns.ServiceLinkTransaction.Outputs;
using Aban360.ReportPool.Persistence.Features.BuiltIns.ServiceLinkTransactions.Contracts;
using Dapper;
using Microsoft.AspNetCore.Authorization;
using Xunit;

public sealed class MeterLifeRefreshTests
{
    [Theory]
    [InlineData(2, 3, 4, 125, "خیابان بهار", "000123", "09121234567", "02112345678")]
    [InlineData(0, null, 0, null, null, null, null, null)]
    public async Task RefreshPreservesClientValuesInBulkCopyRows(
        int? domestic, int? commercial, int? other, int? capacity,
        string? address, string? readingNumber, string? mobileNumber, string? phoneNumber)
    {
        MeterLifeCalculationOutputDto client = new()
        {
            BillId = "123456789",
            WaterInstallationDateJalali = "1390/01/01",
            LatestChangeDateJalali = "1400/01/01",
            DomesticCount = domestic,
            CommercialCount = commercial,
            OtherCount = other,
            ContractualCapacity = capacity,
            Address = address,
            ReadingNumber = readingNumber,
            MobileNumber = mobileNumber,
            PhoneNumber = phoneNumber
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
        Assert.Equal(address, row.Field<string>("Address"));
        Assert.Equal(readingNumber, row.Field<string>("ReadingNumber"));
        Assert.Equal(mobileNumber, row.Field<string>("MobileNumber"));
        Assert.Equal(phoneNumber, row.Field<string>("PhoneNumber"));

        using DataTableReader reader = table.CreateDataReader();
        Assert.True(reader.Read());
        MeterLifeDataOutputDto detail = reader.GetRowParser<MeterLifeDataOutputDto>()(reader);
        JsonElement json = JsonSerializer.SerializeToElement(detail, new JsonSerializerOptions(JsonSerializerDefaults.Web));
        Assert.Equal(address, json.GetProperty("address").GetString());
        Assert.Equal(readingNumber, json.GetProperty("readingNumber").GetString());
        Assert.Equal(mobileNumber, json.GetProperty("mobileNumber").GetString());
        Assert.Equal(phoneNumber, json.GetProperty("phoneNumber").GetString());
    }

    [Fact]
    public void RefreshAndDetailSelectTheContactFieldsFromTheirSnapshots()
    {
        Type type = typeof(IMeterLifeService).Assembly.GetTypes().Single(type => type.Name == "MeterLifeService");
        string refresh = (string)type.GetMethod("GetFromClientTableQuery", BindingFlags.Static | BindingFlags.NonPublic)!
            .Invoke(null, null)!;
        object instance = System.Runtime.CompilerServices.RuntimeHelpers.GetUninitializedObject(type);
        string detail = (string)type.GetMethod("GetFromMeterLifeQuery", BindingFlags.Instance | BindingFlags.NonPublic)!
            .Invoke(instance, null)!;

        Assert.Contains("FROM CustomerWarehouse.dbo.Clients c", refresh);
        Assert.Contains("c.ToDayJalali IS NULL", refresh);
        Assert.Contains("TRIM(c.Address) AS Address", refresh);
        Assert.Contains("TRIM(c.ReadingNumber) AS ReadingNumber", refresh);
        Assert.Contains("TRIM(c.MobileNo) AS MobileNumber", refresh);
        Assert.Contains("TRIM(c.PhoneNo) AS PhoneNumber", refresh);
        Assert.Contains("m.Address, m.ReadingNumber, m.MobileNumber, m.PhoneNumber", detail);
        Assert.Contains("m.ZoneId IN @zoneIds", detail);
    }

    [Fact]
    public void StimulsoftExportWithContactDataRequiresAuthentication()
    {
        Type controller = typeof(MeterLifeDetailController);
        Assert.NotEmpty(controller.GetCustomAttributes<AuthorizeAttribute>(inherit: true));
        Assert.Empty(controller.GetMethod(nameof(MeterLifeDetailController.GetStiReport))!
            .GetCustomAttributes<AllowAnonymousAttribute>(inherit: true));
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
