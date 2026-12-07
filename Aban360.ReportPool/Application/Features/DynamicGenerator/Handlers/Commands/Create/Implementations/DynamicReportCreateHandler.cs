using Aban360.Common.ApplicationUser;
using Aban360.Common.Extensions;
using Aban360.ReportPool.Application.Features.DynamicGenerator.Handlers.Commands.Create.Contracts;
using Aban360.ReportPool.Domain.Features.DynamicGenerator.Entities;
using Aban360.ReportPool.Persistence.Features.DynamicGenerator.Commands.Contracts;

namespace Aban360.ReportPool.Application.Features.DynamicGenerator.Handlers.Commands.Create.Implementations
{
    internal sealed class DynamicReportCreateHandler : IDynamicReportCreateHandler
    {
        private readonly IDynamicReportCommandService _dynamicReportCommandService;

        public DynamicReportCreateHandler(IDynamicReportCommandService dynamicReportCommandService)
        {
            _dynamicReportCommandService = dynamicReportCommandService;
            _dynamicReportCommandService.NotNull(nameof(_dynamicReportCommandService));
        }

        public async Task Handle(IAppUser currentUser, string name, string reportTemplateJson)
        {
            DynamicReport dynamicReport = new()
            {
                Version = 1,
                UserDisplayName = currentUser.FullName,
                ReportTemplateJson = reportTemplateJson,
                InsertLogInfo = "insertLogInfo",
                Name=name,
                UserId=currentUser.UserId
            };
            await _dynamicReportCommandService.Add(dynamicReport);
        }
    }
}
