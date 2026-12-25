using Aban360.ClaimPool.Application.Features.Tracking.Handler.Queries.Contracts;
using Aban360.ClaimPool.Domain.Features.Tracking.Dto;
using Aban360.ClaimPool.Persistence.Features.Tracking.Queries.Contracts;
using Aban360.Common.ApplicationUser;
using Aban360.Common.BaseEntities;
using Aban360.Common.Db.Services;
using Xunit;

public sealed class TrackingFlowBillIdTests
{
    [Theory]
    [InlineData(null, null, false, false)]
    [InlineData("", null, false, false)]
    [InlineData("       ", null, false, false)]
    [InlineData("123456", null, false, false)]
    [InlineData(" 123456 ", null, false, false)]
    [InlineData("1234567", null, false, true)]
    [InlineData("1234567890123", null, false, true)]
    [InlineData(null, "1234567", false, true)]
    [InlineData("1234567", "123456", false, false)]
    [InlineData(null, null, true, true)]
    [InlineData("", null, true, true)]
    [InlineData("       ", null, true, true)]
    [InlineData("123456", null, true, true)]
    [InlineData("1234567", null, true, true)]
    [InlineData("1234567", "123456", true, true)]
    public async Task HasBillIdPreservesMembersResultOrUsesFinalBillId(string? original, string? repaired, bool hasMember, bool expected)
    {
        TrackingDisplayFlowHeaderOutputDto header = new()
        {
            ZoneId = 1,
            BillId = original,
            HasBillId = hasMember
        };
        ReportOutput<TrackingDisplayFlowHeaderOutputDto, TrackingDisplayFlowDateOutputDto> report =
            new("Tracking", header, []);
        Type handlerType = typeof(ITrackingFlowGetHandler).Assembly.GetType(
            "Aban360.ClaimPool.Application.Features.Tracking.Handler.Queries.Implementations.TrackingFlowGetHandler", true)!;
        TrackingQueries queries = new(report, repaired);
        ITrackingFlowGetHandler handler = (ITrackingFlowGetHandler)Activator.CreateInstance(
            handlerType, queries, new AllowedZone())!;

        ReportOutput<TrackingDisplayFlowHeaderOutputDto, TrackingDisplayFlowDateOutputDto> result =
            await handler.Handle(123, new AppUserManual(), CancellationToken.None);

        Assert.Same(report, result);
        Assert.Equal(repaired ?? original, result.ReportHeader.BillId);
        Assert.Equal(expected, result.ReportHeader.HasBillId);
        Assert.True(queries.PersistBillId);
    }

    [Fact]
    public async Task ReadOnlyFlowReturnsResolvedBillIdWithoutRequestingPersistence()
    {
        TrackingDisplayFlowHeaderOutputDto header = new() { ZoneId = 1 };
        ReportOutput<TrackingDisplayFlowHeaderOutputDto, TrackingDisplayFlowDateOutputDto> report = new("Tracking", header, []);
        TrackingQueries queries = new(report, "1234567890123");
        Type handlerType = typeof(ITrackingFlowGetHandler).Assembly.GetType(
            "Aban360.ClaimPool.Application.Features.Tracking.Handler.Queries.Implementations.TrackingFlowGetHandler", true)!;
        ITrackingFlowGetHandler handler = (ITrackingFlowGetHandler)Activator.CreateInstance(handlerType, queries, new AllowedZone())!;

        ReportOutput<TrackingDisplayFlowHeaderOutputDto, TrackingDisplayFlowDateOutputDto> result =
            await handler.Handle(123, new AppUserManual(), CancellationToken.None, persistBillIdRepair: false);

        Assert.Equal("1234567890123", result.ReportHeader.BillId);
        Assert.True(result.ReportHeader.HasBillId);
        Assert.False(queries.PersistBillId);
    }

    private sealed class TrackingQueries(
        ReportOutput<TrackingDisplayFlowHeaderOutputDto, TrackingDisplayFlowDateOutputDto> report,
        string? repaired) : ITrackingKartableQueryService
    {
        public Task<ReportOutput<TrackingDisplayFlowHeaderOutputDto, TrackingDisplayFlowDateOutputDto>> Get(int trackNumber) =>
            Task.FromResult(report);

        public bool? PersistBillId { get; private set; }

        public Task<string?> RepairBillId(int trackNumber, bool persist = true)
        {
            PersistBillId = persist;
            return Task.FromResult(repaired);
        }
    }

    private sealed class AllowedZone : ICommonZoneService
    {
        public Task<IEnumerable<int>> GetMyZoneIds(IAppUser appUser) => Task.FromResult<IEnumerable<int>>([1]);
        public Task<IEnumerable<NumericDictionary>> GetIdTitle(IAppUser appUser) => throw new NotSupportedException();
        public Task<IEnumerable<int>> IsUserInZone(IAppUser appUser, int zoneId) => throw new NotSupportedException();
        public Task<IEnumerable<int>> IsUserInZone(IAppUser appUser, IEnumerable<int> zoneIds) => throw new NotSupportedException();
        public Task<IEnumerable<int>> IsUserInZone(Guid userId, int zoneId) => throw new NotSupportedException();
        public Task<NumericDictionary> GetDefault(IAppUser appUser) => throw new NotSupportedException();
        public Task<NumericDictionary> GetDefaultRegion(IAppUser appUser) => throw new NotSupportedException();
    }
}
