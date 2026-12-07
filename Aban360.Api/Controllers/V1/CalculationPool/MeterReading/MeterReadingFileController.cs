using Aban360.CalculationPool.Application.Features.MeterReading.Handlers.Commands.Update.Contracts;
using Aban360.CalculationPool.Domain.Features.MeterReading.Dtos.Commands;
using Aban360.CalculationPool.Domain.Features.MeterReading.Dtos.Queries;
using Aban360.Common.Categories.ApiResponse;
using Aban360.Common.Extensions;
using Microsoft.AspNetCore.Mvc;
using Aban360.Api.Cronjobs;
using Aban360.CalculationPool.Application.Features.MeterReading.Handlers.Commands.Creata.Contracts;
using Aban360.Common.BaseEntities;
using Aban360.Common.Db.Services;
using Aban360.ReportPool.Domain.Base;
using Aban360.ReportPool.Domain.Features.InvoiceInfo.Dto;
using Aban360.CalculationPool.Application.Features.Base;
using IMeterReadingFileReportsService = global::Aban360.CalculationPool.Application.Features.MeterReading.Services.IMeterReadingFileReportsService;

namespace Aban360.Api.Controllers.V1.CalculationPool.MeterReading
{
    public class MeterReadingFileController : BaseController
    {
        private readonly IChangeDateBatchHandler _changeDateBatchHandler;
        private readonly IMeterReadingExcelFileCreateHandler _meterReadingExcelFileCreateHandler;
        private readonly IMeterReadingExcelMultiZoneFileCreateHandler _meterReadingMultiZoneFileHandler;
        private readonly IMeterReadingFileReportsService _meterReadingFileReportsService;
        private readonly ICommonZoneService _commonZoneService;
        private readonly IReportGenerator _reportGenerator;
        private readonly IMeterReadingFileCreateHandler _meterReadingFileCreateHandler;
        private readonly IMeterReadingUploadDbFileWithSendCloseSmsJobService _meterReadingUploadDbFileWithSendSmsJobService;
        public MeterReadingFileController(IChangeDateBatchHandler changeDateBatchHandler, IMeterReadingExcelFileCreateHandler meterReadingExcelFileCreateHandler, IMeterReadingExcelMultiZoneFileCreateHandler meterReadingMultiZoneFileHandler, IMeterReadingFileReportsService meterReadingFileReportsService, ICommonZoneService commonZoneService, IReportGenerator reportGenerator, IMeterReadingFileCreateHandler meterReadingFileCreateHandler, IMeterReadingUploadDbFileWithSendCloseSmsJobService meterReadingUploadDbFileWithSendSmsJobService)
        {
            _changeDateBatchHandler = changeDateBatchHandler;
            _changeDateBatchHandler.NotNull(nameof(changeDateBatchHandler));
            _meterReadingExcelFileCreateHandler = meterReadingExcelFileCreateHandler;
            _meterReadingExcelFileCreateHandler.NotNull(nameof(meterReadingExcelFileCreateHandler));
            _meterReadingMultiZoneFileHandler = meterReadingMultiZoneFileHandler;
            _meterReadingMultiZoneFileHandler.NotNull(nameof(meterReadingMultiZoneFileHandler));
            _meterReadingFileReportsService = meterReadingFileReportsService;
            _meterReadingFileReportsService.NotNull(nameof(meterReadingFileReportsService));
            _commonZoneService = commonZoneService;
            _commonZoneService.NotNull(nameof(commonZoneService));
            _reportGenerator = reportGenerator;
            _reportGenerator.NotNull(nameof(reportGenerator));
            _meterReadingFileCreateHandler = meterReadingFileCreateHandler;
            _meterReadingFileCreateHandler.NotNull(nameof(meterReadingFileCreateHandler));
            _meterReadingUploadDbFileWithSendSmsJobService = meterReadingUploadDbFileWithSendSmsJobService;
            _meterReadingUploadDbFileWithSendSmsJobService.NotNull(nameof(meterReadingUploadDbFileWithSendSmsJobService));
        }

        [HttpPost]
        [Route("~/v1/meter-reading-file/change-date-batch")]
        [ProducesResponseType(typeof(ApiResponseEnvelope<ChangeDateBatchOutputDto>), StatusCodes.Status200OK)]
        public async Task<IActionResult> ChangeDate([FromBody] ChangeDateBatchInputDto input, CancellationToken cancellationToken)
        {
            ChangeDateBatchOutputDto result = await _changeDateBatchHandler.Handle(input, CurrentUser, cancellationToken);
            return Ok(result);
        }

        [HttpPost]
        [Route("~/v1/meter-reading-file/upload-excel")]
        [ProducesResponseType(typeof(ApiResponseEnvelope<ReportOutput<MeterReadingDetailHeaderOutputDto, MeterReadingDetailCreateDto>>), StatusCodes.Status200OK)]
        [ActionName("Upload")]
        public async Task<IActionResult> UploadFromMeterReadingExcelFile([FromForm] MeterReadingExcelFileCreateDto input, CancellationToken cancellationToken)
        {
            ReportOutput<MeterReadingDetailHeaderOutputDto, MeterReadingDetailCreateDto> result = await _meterReadingExcelFileCreateHandler.Handle(input, CurrentUser, cancellationToken);
            return Ok(result);
        }

        [HttpPost]
        [Route("~/v1/meter-reading-file/upload-multi-zone-excel")]
        [ProducesResponseType(typeof(ApiResponseEnvelope<ReportOutput<MeterReadingDetailHeaderOutputDto, MeterReadingDetailCreateDto>>), StatusCodes.Status200OK)]
        public async Task<IActionResult> UploadMultiZone([FromForm] MeterReadingExcelFileCreateDto input, CancellationToken cancellationToken)
        {
            ReportOutput<MeterReadingDetailHeaderOutputDto, MeterReadingDetailCreateDto> result = await _meterReadingMultiZoneFileHandler.Handle(input, CurrentUser, cancellationToken);
            return Ok(result);
        }

        [HttpPost]
        [Route("~/v1/meter-reading-file/download-excel/{connectionId}")]
        public async Task<IActionResult> Download(string connectionId, [FromBody] MeterReadingExcelFileDownloadDto input, CancellationToken cancellationToken)
        {
            await _commonZoneService.IsUserInZone(CurrentUser, input.ZoneId);
            ReportOutput<MeterReadingExcelFileDownloadHeaderOutputDto, MeterReadingExcelFileDownloadDateOutputDto> result = await _meterReadingFileReportsService.MeterReadingDownloadExcelFileAsync(input, cancellationToken);
            await _reportGenerator.FireAndInform(input, cancellationToken, _meterReadingFileReportsService.MeterReadingDownloadExcelFileAsync, CurrentUser, ReportLiterals.MeterReadingExcelFile, connectionId);
            return Ok(result);
        }

        [HttpPost]
        [Route("~/v1/meter-reading-file/download-multi-zone-excel/{connectionId}")]
        public async Task<IActionResult> DownloadMultiZone(string connectionId, [FromBody] MeterReadingExcelFileDownloadDto input, CancellationToken cancellationToken)
        {
            await _commonZoneService.IsUserInZone(CurrentUser, input.ZoneId);
            ReportOutput<MeterReadingExcelFileDownloadHeaderOutputDto, MeterReadingExcelFileDownloadDateOutputDto> result = await _meterReadingFileReportsService.MeterReadingDownloadExcelFileAsync(input, cancellationToken);
            await _reportGenerator.FireAndInform(input, cancellationToken, _meterReadingFileReportsService.MeterReadingDownloadExcelFileAsync, CurrentUser, ReportLiterals.MeterReadingExcelFile, connectionId);
            return Ok(result);
        }

        [HttpPost]
        [Route("~/v1/meter-reading-file/upload")]
        [ProducesResponseType(typeof(ApiResponseEnvelope<MeterReadingFileCreateOutputDto>), StatusCodes.Status200OK)]
        [ActionName("Upload")]
        public async Task<IActionResult> UploadFromMeterReadingFileUpload([FromForm] MeterReadingFileCreateDto input, CancellationToken cancellationToken)
        {
            //MeterReadingFileCreateOutputDto result = await _meterReadingFileHandle.Handle(input, CurrentUser, cancellationToken);
            //return Ok(result);
            await _meterReadingUploadDbFileWithSendSmsJobService.Upload(input, CurrentUser, cancellationToken);
            return Ok(input);
        }
    }
}
