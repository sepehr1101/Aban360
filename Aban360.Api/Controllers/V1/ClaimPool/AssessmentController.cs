using Aban360.BlobPool.Persistence.Features.DmsServices.Queries.Contracts;
using Aban360.ClaimPool.Domain.Features.AssessmentApk.Queries;
using Aban360.ClaimPool.Domain.Features.Land.Dto.Commands;
using Aban360.Common.Categories.ApiResponse;
using Aban360.Common.Db.Constants.Literals;
using Aban360.Common.Extensions;
using Microsoft.AspNetCore.Mvc;
using Aban360.ClaimPool.Application.Features.Request.Handler.Commands.Create.Contracts;
using Aban360.ClaimPool.Application.Features.Request.Handler.Queries.Contracts;
using Aban360.ClaimPool.Domain.Features.Request.Dto.Commands;
using Aban360.ClaimPool.Domain.Features.Request.Dto.Queries;
using Aban360.Common.BaseEntities;
using Aban360.Common.Db.Services;
using Aban360.Common.Exceptions;
using Aban360.Common.Literals;
using Aban360.NotificationPool.Application.Features.Sms;
using Hangfire;
using Microsoft.AspNetCore.Authorization;
using Newtonsoft.Json.Linq;
using Aban360.Api.Cronjobs;
using Aban360.ReportPool.Domain.Base;
using Aban360.Api.Filters;
using IAssessmentLookupsService = global::Aban360.ClaimPool.Application.Features.Request.Services.IAssessmentLookupsService;
using IAssessmentApkService = global::Aban360.ClaimPool.Application.Features.AssessmentApk.Services.IAssessmentApkService;

namespace Aban360.Api.Controllers.V1.ClaimPool
{
    public class AssessmentController : BaseController
    {
        private readonly IAssessmentApkService _assessmentApkService;
        private string _apkContentType = DirectoryLiterals.ApplicationContentType;
        private readonly IHttpContextAccessor _contextAccessor;
        private readonly ISetAssessmentResultHandler _setAssessmentResultHandler;
        private readonly IAssessmentResultCompletionHandler _assessmentResultCompletionHandler;
        private readonly ISetAssessmentTimeHandler _setAssessmentTimeHandler;
        private readonly ISetLightAssessmentResultHandler _setLightAssessmentResultHandler;
        private readonly ISetPreAssessmentResultHandler _setPreAssessmentResultHandler;
        private readonly IAssessmentLookupsService _assessmentLookupsService;
        private readonly IReAssessmentRequestHandler _reAssessmentRequestHandler;
        private readonly ISmsOldHandler _smsOldHandler;
        private readonly IBackgroundJobClient _backgroundJobClient;
        private readonly IReportGenerator _reportGenerator;
        private readonly IAssessmentTaskGetAllHandler _assessmentTaskHandler;
        private readonly IOpenKmMetaDataQueryServices _openKmMetaDataQueryService;
        public AssessmentController(IAssessmentApkService assessmentApkService, IHttpContextAccessor contextAccessor, ISetAssessmentResultHandler setAssessmentResultHandler, IAssessmentResultCompletionHandler assessmentResultCompletionHandler, ISetAssessmentTimeHandler setAssessmentTimeHandler, ISetLightAssessmentResultHandler setLightAssessmentResultHandler, ISetPreAssessmentResultHandler setPreAssessmentResultHandler, IAssessmentLookupsService assessmentLookupsService, IReAssessmentRequestHandler reAssessmentRequestHandler, ISmsOldHandler smsOldHandler, IBackgroundJobClient backgroundJobClient, IReportGenerator reportGenerator, IAssessmentTaskGetAllHandler assessmentTaskHandler, IOpenKmMetaDataQueryServices openKmMetaDataQueryService)
        {
            _assessmentApkService = assessmentApkService;
            _assessmentApkService.NotNull(nameof(assessmentApkService));
            _contextAccessor = contextAccessor;
            _contextAccessor.NotNull(nameof(contextAccessor));
            _setAssessmentResultHandler = setAssessmentResultHandler;
            _setAssessmentResultHandler.NotNull(nameof(setAssessmentResultHandler));
            _assessmentResultCompletionHandler = assessmentResultCompletionHandler;
            _assessmentResultCompletionHandler.NotNull(nameof(assessmentResultCompletionHandler));
            _setAssessmentTimeHandler = setAssessmentTimeHandler;
            _setAssessmentTimeHandler.NotNull(nameof(setAssessmentTimeHandler));
            _setLightAssessmentResultHandler = setLightAssessmentResultHandler;
            _setLightAssessmentResultHandler.NotNull(nameof(setLightAssessmentResultHandler));
            _setPreAssessmentResultHandler = setPreAssessmentResultHandler;
            _setPreAssessmentResultHandler.NotNull(nameof(setPreAssessmentResultHandler));
            _assessmentLookupsService = assessmentLookupsService;
            _assessmentLookupsService.NotNull(nameof(assessmentLookupsService));
            _reAssessmentRequestHandler = reAssessmentRequestHandler;
            _reAssessmentRequestHandler.NotNull(nameof(reAssessmentRequestHandler));
            _smsOldHandler = smsOldHandler;
            _smsOldHandler.NotNull(nameof(smsOldHandler));
            _backgroundJobClient = backgroundJobClient;
            _backgroundJobClient.NotNull(nameof(backgroundJobClient));
            _reportGenerator = reportGenerator;
            _reportGenerator.NotNull(nameof(_reportGenerator));
            _assessmentTaskHandler = assessmentTaskHandler;
            _assessmentTaskHandler.NotNull(nameof(assessmentTaskHandler));
            _openKmMetaDataQueryService = openKmMetaDataQueryService;
            _openKmMetaDataQueryService.NotNull(nameof(openKmMetaDataQueryService));
        }

        [HttpPost, HttpGet]
        [Route("~/v1/assessment/apk-validate/{userVersion}")]
        [ProducesResponseType(typeof(ApiResponseEnvelope<AssessmentApkValidateOutputDto>), StatusCodes.Status200OK)]
        public IActionResult ValidateVersion(string userVersion, CancellationToken cancellationToken)
        {
            AssessmentApkValidateOutputDto result = _assessmentApkService.AssessmentApkValidateVersion(userVersion, cancellationToken);
            return Ok(result);
        }

        [HttpGet]
        [Route("~/v1/assessment/apk-latest")]
        [ProducesResponseType(typeof(ApiResponseEnvelope<UsageGroup1InsertDto>), StatusCodes.Status200OK)]
        public FileResult GetLatestApk(CancellationToken cancellationToken)
        {
            var(fileStream, fileName) = _assessmentApkService.AssessmentApkLatestDownload(cancellationToken);
            return File(fileStream, _apkContentType, fileName, enableRangeProcessing: true);
        }

        [HttpPost]
        [Route("~/v1/assessment/result")]
        [ProducesResponseType(typeof(ApiResponseEnvelope<AssessmentResultInputDto>), StatusCodes.Status200OK)]
        public async Task<IActionResult> SetReult(CancellationToken cancellationToken)
        {
            int examinerCode = UserService.GetUserCode(CurrentUser.Username);
            AssessmentResultInputDto inputDto = await _setAssessmentResultHandler.Handle(examinerCode, cancellationToken);
            return Ok(inputDto);
        }

        [HttpPost]
        [Route("~/v1/assessment/result-completion")]
        [ProducesResponseType(typeof(ApiResponseEnvelope<AssessmentResultInputDto>), StatusCodes.Status200OK)]
        public async Task<IActionResult> SetCompletionReult(CancellationToken cancellationToken)
        {
            AssessmentResultInputDto inputDto = await _assessmentResultCompletionHandler.Handle(CurrentUser, cancellationToken);
            return Ok(inputDto);
        }

        [HttpPost]
        [Route("~/v1/assessment/result-assessment-sti")]
        [ProducesResponseType(typeof(ApiResponseEnvelope<JsonReportId>), StatusCodes.Status200OK)]
        [AllowAnonymous]
        public async Task<IActionResult> GetResultAssessmentSti([FromBody] GuidInput input, CancellationToken cancellationToken)
        {
            int reportCode = 2021;
            JsonReportId reportId = await GetSetResultJsonReport(input.Input, reportCode, cancellationToken);
            return Ok(reportId);
        }

        [HttpPost]
        [Route("~/v1/assessment/result-address-sti")]
        [ProducesResponseType(typeof(ApiResponseEnvelope<JsonReportId>), StatusCodes.Status200OK)]
        public async Task<IActionResult> GetResultAddressSti([FromBody] GuidInput input, CancellationToken cancellationToken)
        {
            int reportCode = 2022;
            JsonReportId reportId = await GetSetResultJsonReport(input.Input, reportCode, cancellationToken);
            return Ok(reportId);
        }

        [HttpPost]
        [Route("~/v1/assessment/result-trench-sti")]
        [ProducesResponseType(typeof(ApiResponseEnvelope<JsonReportId>), StatusCodes.Status200OK)]
        public async Task<IActionResult> GetResultTrenchSti([FromBody] GuidInput input, CancellationToken cancellationToken)
        {
            int reportCode = 2023;
            JsonReportId reportId = await GetSetResultJsonReport(input.Input, reportCode, cancellationToken);
            return Ok(reportId);
        }

        [HttpPost]
        [Route("~/v1/assessment/set-time")]
        [ProducesResponseType(typeof(ApiResponseEnvelope<SetAssessmentTimeOutputDto>), StatusCodes.Status200OK)]
        public async Task<IActionResult> SetTime([FromBody] AssessmentSetTimeInputDto inputDto, CancellationToken cancellationToken)
        {
            int examinerCode = UserService.GetUserCode(CurrentUser.Username);
            SetAssessmentTimeDataOutputDto result = await _setAssessmentTimeHandler.Handle(inputDto, examinerCode, cancellationToken);
            SetAssessmentTimeOutputDto outputDto = GetAssessmentTimeOutputDto(inputDto.HasCustomerSms, inputDto.HasAssessmentSms, result);
            return Ok(outputDto);
        }

        [HttpPost]
        [Route("~/v1/assessment/set-light-result")]
        [ProducesResponseType(typeof(ApiResponseEnvelope<MoshtrakUpdateInputDto>), StatusCodes.Status200OK)]
        public async Task<IActionResult> SetAssessmentLite([FromBody] LightAssessmentResultInputDto inputDto, CancellationToken cancellationToken)
        {
            int userName = UserService.GetUserCode(CurrentUser.Username);
            await _setLightAssessmentResultHandler.Handle(inputDto, userName, cancellationToken);
            return Ok(inputDto);
        }

        [HttpPost]
        [Route("~/v1/assessment/set-pre-result")]
        [ProducesResponseType(typeof(ApiResponseEnvelope<MoshtrakUpdateInputDto>), StatusCodes.Status200OK)]
        public async Task<IActionResult> SetPreAssessment([FromBody] PreAssessmentResultInputDto inputDto, CancellationToken cancellationToken)
        {
            int userName = UserService.GetUserCode(CurrentUser.Username);
            await _setPreAssessmentResultHandler.Handle(inputDto, userName, cancellationToken);
            return Ok(inputDto);
        }

        [HttpPost]
        [Route("~/v1/assessment/reAssessment")]
        [ProducesResponseType(typeof(ApiResponseEnvelope<SetAssessmentTimeOutputDto>), StatusCodes.Status200OK)]
        public async Task<IActionResult> ReAssessment([FromBody] SetReAssessmentTimeInputDto inputDto, CancellationToken cancellationToken)
        {
            int userName = UserService.GetUserCode(CurrentUser.Username);
            SetAssessmentTimeDataOutputDto result = await _reAssessmentRequestHandler.Handle(inputDto, userName, CurrentUser, cancellationToken);
            SetAssessmentTimeOutputDto outputDto = GetAssessmentTimeOutputDto(hasCustomerSms: true, hasAssessmentSms: true, result);
            return Ok(outputDto);
        }

        private SetAssessmentTimeOutputDto GetAssessmentTimeOutputDto(bool hasCustomerSms, bool hasAssessmentSms, SetAssessmentTimeDataOutputDto result)
        {
            if (result.AssessmentCode == 0)
            {
                return new SetAssessmentTimeOutputDto(result.TrackNumber, false, false, null, null);
            }

            string customerText = string.Format(SmsTemplates.RequestTimeSet, result.AssessmentName, result.AssessmentMobileNumber, result.AssessmentDateJalai, result.TrackNumber);
            string assessmentText = result.ServiceGroupId == 1 ? string.Format(SmsTemplates.NewRequestTimeSetAssessment, result.AssessmentName, result.AssessmentDateJalai, result.Address, result.FullName, result.NeighbourBillId, result.MobileNumber, result.ServiceSelectedList, result.TrackNumber, result.NeighbourBillId) : string.Format(SmsTemplates.AfterSaleRequestTimeSetAssessment, result.AssessmentName, result.AssessmentDateJalai, result.Address, result.FullName, result.BillId, result.MobileNumber, result.ServiceSelectedList, result.TrackNumber);
            if (hasAssessmentSms)
            {
                _backgroundJobClient.Enqueue(() => _smsOldHandler.SendNew(result.AssessmentMobileNumber, assessmentText, result.TrackId));
            }

            if (hasCustomerSms)
            {
                _backgroundJobClient.Enqueue(() => _smsOldHandler.SendNew(result.MobileNumber, customerText, result.TrackId));
            }

            return new SetAssessmentTimeOutputDto(result.TrackNumber, hasAssessmentSms, hasCustomerSms, hasAssessmentSms ? assessmentText : null, hasCustomerSms ? customerText : null);
        }

        private async Task<JsonReportId> GetSetResultJsonReport(Guid id, int reportCode, CancellationToken cancellationToken)
        {
            AssessmentDataOutputDto result = await _assessmentLookupsService.AssessmentByTrackIdGetAsync(id, cancellationToken);
            if (result is null || result.AllInJson is null || string.IsNullOrWhiteSpace(result.AllInJson))
            {
                throw new InvalidTrackingException(ExceptionLiterals.InvalidShowPreviousRequest);
            }

            JObject jsonObject = new JObject
            {
                ["reportData"] = JToken.Parse(result.AllInJson)
            };
            // Transform the embedded JSON string into an actual array
            JObject reportData = (JObject)jsonObject["reportData"];
            if (reportData != null)
            {
                var property = reportData.Property("commercialUnitsDetailsJson");
                if (property != null && property.Value.Type == JTokenType.String)
                {
                    string arrayJson = property.Value.ToString();
                    // Guard against empty / whitespace JSON string
                    if (!string.IsNullOrWhiteSpace(arrayJson))
                    {
                        // Parse the string into a JArray and replace the value
                        property.Value = JToken.Parse(arrayJson);
                    }
                    else
                    {
                        // Optionally set to an empty array or leave as null
                        property.Value = new JArray();
                    }
                }
            }

            JsonReportId reportId = await JsonOperation.ExportToJsonFlat(jsonObject, cancellationToken, reportCode);
            return reportId;
        }

        [HttpGet]
        [Route("~/v1/assessment/duplicate-dictionary")]
        [ProducesResponseType(typeof(ApiResponseEnvelope<IEnumerable<NumericDictionary>>), StatusCodes.Status200OK)]
        public IActionResult GetDictionary(CancellationToken cancellationToken)
        {
            IEnumerable<NumericDictionary> result = _assessmentLookupsService.AssessmentDuplicateParametersGetAsync(cancellationToken);
            return Ok(result);
        }

        [HttpPost]
        [Route("~/v1/assessment/duplicate-raw")]
        [ProducesResponseType(typeof(ApiResponseEnvelope<ReportOutput<AssessmentDuplicatHeaderOutputDto, AssessmentDuplicateDetailDataOutputDto>>), StatusCodes.Status200OK)]
        public async Task<IActionResult> GetRaw([FromBody] AssessmentDuplicateInputDto inputDto, CancellationToken cancellationToken)
        {
            ReportOutput<AssessmentDuplicatHeaderOutputDto, AssessmentDuplicateDetailDataOutputDto> result = await _assessmentLookupsService.AssessmentDuplicateDetailAsync(inputDto, cancellationToken);
            return Ok(result);
        }

        [HttpPost]
        [Route("~/v1/assessment/duplicate-excel/{connectionId}")]
        public async Task<IActionResult> GetExcel(string connectionId, AssessmentDuplicateInputDto inputDto, CancellationToken cancellationToken)
        {
            await _reportGenerator.FireAndInform(inputDto, cancellationToken, _assessmentLookupsService.AssessmentDuplicateDetailAsync, CurrentUser, ReportLiterals.ConsumptionManagerDetail, connectionId);
            return Ok(inputDto);
        }

        [HttpPost, HttpGet]
        [Route("~/v1/assessment/task")]
        [ProducesResponseType(typeof(ApiResponseEnvelope<AssessmentTasksOutputDto>), StatusCodes.Status200OK)]
        public async Task<IActionResult> GetAll(CancellationToken cancellationToken)
        {
            int examinerCode = UserService.GetUserCode(CurrentUser.Username);
            AssessmentTasksOutputDto result = await _assessmentTaskHandler.Handle(examinerCode, cancellationToken);
            result.ArchiveFileTypes = await _openKmMetaDataQueryService.GetFileTitles();
            return Ok(result);
        }

        [HttpGet]
        [Route("~/v1/assessment/locations/{trackId}")]
        [ProducesResponseType(typeof(ApiResponseEnvelope<AssessmentLocationsGetDto>), StatusCodes.Status200OK)]
        public async Task<IActionResult> GetLocations(Guid trackId, CancellationToken cancellationToken)
        {
            AssessmentLocationsGetDto result = await _assessmentLookupsService.AssessmentLocatoinsGetAsync(trackId, cancellationToken);
            return Ok(result);
        }

        [HttpPost]
        [Route("~/v1/assessment/duplicate")]
        [ProducesResponseType(typeof(ApiResponseEnvelope<ReportOutput<AssessmentDuplicatHeaderOutputDto, AssessmentDuplicateDetailDataOutputDto>>), StatusCodes.Status200OK)]
        public async Task<IActionResult> GetDuplicateDetail([FromBody] AssessmentDuplicateInputDto inputDto, CancellationToken cancellationToken)
        {
            ReportOutput<AssessmentDuplicatHeaderOutputDto, AssessmentDuplicateDetailDataOutputDto> result = await _assessmentLookupsService.AssessmentDuplicateDetailAsync(inputDto, cancellationToken);
            return Ok(result);
        }
    }
}
