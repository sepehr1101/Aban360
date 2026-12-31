using Aban360.ClaimPool.Application.Features.Request.Handler.Queries.Contracts;
using Aban360.ClaimPool.Persistence.Features.Request.Queries.Contracts;
using Aban360.Common.BaseEntities;
using Aban360.Common.Extensions;
using Aban360.ReportPool.Domain.Base;

namespace Aban360.ClaimPool.Application.Features.Request.Services;
public interface IRequestDictionariesService
{
    Task<IEnumerable<NumericDictionary>> ServiceGroupGetAllAsync(bool isReturn, CancellationToken cancellationToken);
    Task<IEnumerable<NumericDictionary>> TrackingResultGetAllAsync(CancellationToken cancellationToken);
    Task<IEnumerable<NumericDictionary>> KartableStatusesGetAsync(CancellationToken cancellationToken);
    IEnumerable<NumericDictionary> RequestTypesGet();
}

internal sealed class RequestDictionariesService : IRequestDictionariesService
{
    private readonly IRequestStatusQueryService _requestStatusQueryService;

    public RequestDictionariesService(IT100QueryService t100QueryService, IT64QueryService trackingResultQueryService, IRequestStatusQueryService requestStatusQueryService)
    {
        _t100QueryService = t100QueryService;
        _t100QueryService.NotNull(nameof(t100QueryService));
        _trackingResultQueryService = trackingResultQueryService;
        _trackingResultQueryService.NotNull(nameof(trackingResultQueryService));
        _requestStatusQueryService = requestStatusQueryService;
    }

    private readonly IT100QueryService _t100QueryService;
    public async Task<IEnumerable<NumericDictionary>> ServiceGroupGetAllAsync(bool isReturn, CancellationToken cancellationToken)
    {
        return await _t100QueryService.Get(isReturn);
    }

    private readonly IT64QueryService _trackingResultQueryService;
    public async Task<IEnumerable<NumericDictionary>> TrackingResultGetAllAsync(CancellationToken cancellationToken)
    {
        IEnumerable<NumericDictionary> trackingResultsDictionary = await _trackingResultQueryService.Get();
        return trackingResultsDictionary;
    }

    public Task<IEnumerable<NumericDictionary>> KartableStatusesGetAsync(CancellationToken cancellationToken)
        => _requestStatusQueryService.GetKartableStatusesAsync(cancellationToken);

    public IEnumerable<NumericDictionary> RequestTypesGet() =>
    [
        new NumericDictionary(ReportLiterals.SaleRequestTypeId, "انشعاب جدید"),
        new NumericDictionary(ReportLiterals.AfterSaleRequestTypeId, "پس از فروش")
    ];
}
