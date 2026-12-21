using Aban360.ClaimPool.Domain.Features.Request.Dto.Queries;
using Aban360.ClaimPool.Persistence.Features.Request.Queries.Implementations;
using Aban360.Common.ApplicationUser;
using Aban360.Common.BaseEntities;
using Aban360.Common.Extensions;
using Aban360.ReportPool.Domain.Base;

namespace Aban360.ClaimPool.Application.Features.Request.Handler.Queries.Implementations
{
    public interface IRequestToRegisterHandler
    {
        Task<ReportOutput<RequestToRegisterHeaderGetDto, RequestToRegisterGetDto>> Handle(int zoneId, IAppUser appUser, CancellationToken cancellationToken);
    }
    internal sealed class RequestToRegisterHandler : IRequestToRegisterHandler
    {
        private readonly IRequestToRegisterQueryService _requestToRegisterQueryService;
        static string _title = ReportLiterals.RequestToRegister;
        public RequestToRegisterHandler(IRequestToRegisterQueryService requestToRegisterQueryService)
        {
            _requestToRegisterQueryService = requestToRegisterQueryService;
            _requestToRegisterQueryService.NotNull(nameof(requestToRegisterQueryService));
        }

        public async Task<ReportOutput<RequestToRegisterHeaderGetDto, RequestToRegisterGetDto>> Handle(int zoneId,IAppUser appUser, CancellationToken cancellationToken)
        {
            IEnumerable<RequestToRegisterGetDto> data = await _requestToRegisterQueryService.Get(zoneId);
            RequestToRegisterHeaderGetDto header = new()
            {
                CustomerCount=data?.DistinctBy(d=>d.CustomerNumber)?.Count()??0,
                RecordCount = data?.Count() ?? 0,
                Title = _title,
            };
            ReportOutput<RequestToRegisterHeaderGetDto, RequestToRegisterGetDto> result = new(_title, header, data);

            return result;
        }
    }
}
