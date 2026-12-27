using DNTPersianUtils.Core;
using Aban360.CalculationPool.Application.Features.Base;
using Aban360.CalculationPool.Domain.Features.Bill.Dtos.Queries;
using Aban360.CalculationPool.Domain.Features.CollectBills.Inputs;
using Aban360.CalculationPool.Domain.Features.CollectBills.Outputs;
using Aban360.Common.BaseEntities;
using Aban360.Common.Categories.ApiResponse;
using Aban360.Common.Db.Constants.Literals;
using Aban360.Common.Exceptions;
using Aban360.Common.Extensions;
using Aban360.Common.Literals;
using Aban360.Common.Timing;
using Microsoft.AspNetCore.Mvc;
using Aban360.CalculationPool.Application.Features.CollectBills.Services;

namespace Aban360.Api.Controllers.V1.CalculationPool.CollectBills
{
    [Route("v1/collect-bills")]
    public class CollectBillsController : BaseController
    {
        private readonly ICollectBillsApplicationService _collectBillsService;
        private string _zipContentType = DirectoryLiterals.ZipFileContentType;
        public CollectBillsController(ICollectBillsApplicationService collectBillsService)
        {
            _collectBillsService = collectBillsService;
            _collectBillsService.NotNull(nameof(collectBillsService));
        }

        /// <summary>ساخت و دانلود فایل ZIP اطلاعات یک روز مشخص</summary>
        /// <remarks>تاریخ شمسی با قالب yyyy/MM/dd در dateJalali ارسال شود. برای فرانت از POST با بدنه JSON استفاده کنید. پاسخ موفق خود فایل ZIP است، نه JSON؛ پاسخ را به‌صورت blob دریافت کنید.</remarks>
        [HttpPost]
        [Route("file-create")]
        public async Task<FileStreamResult> CreateFile(CollectBillsByDateJalaliInputDto inputDto, CancellationToken cancellationToken)
        {
            CollectBillsDate.NotFuture(CollectBillsDate.Parse(inputDto.DateJalali));
            CollectBillsGetZipFileInfo zipFileInfo = await _collectBillsService.CollectBillsFileCreateAsync(inputDto.DateJalali, CurrentUser, cancellationToken);
            if (!System.IO.File.Exists(zipFileInfo.FilePath))
            {
                throw new InvalidBillCommandException(ExceptionLiterals.NotFoundFolder);
            }

            FileStream fileStream = new FileStream(zipFileInfo.FilePath, FileMode.Open, FileAccess.Read, FileShare.Read);
            return File(fileStream, _zipContentType, zipFileInfo.FileName);
        }

        /// <summary>گزارش وضعیت پردازش و ارسال فایل‌ها در بازه زمانی</summary>
        /// <remarks>fromDateJalali و toDateJalali با قالب yyyy/MM/dd در بدنه JSON ارسال شوند. پاسخ، گزارش JSON شامل آخرین مرحله، توضیحات و نام فایل است؛ این متد دانلود انجام نمی‌دهد.</remarks>
        [HttpPost]
        [Route("get")]
        [ProducesResponseType(typeof(ApiResponseEnvelope<ReportOutput<CollectBillsDetailWithLastStepHeaderOutputDto, CollectBillsDetailWithLastStepDataOutputDto>>), StatusCodes.Status200OK)]
        public async Task<IActionResult> GetFile([FromBody] CollectBillsDetialReportInputDto inputDto, CancellationToken cancellationToken)
        {
            ReportOutput<CollectBillsDetailWithLastStepHeaderOutputDto, CollectBillsDetailWithLastStepDataOutputDto> result = await _collectBillsService.GetDetailWithLastStepAsync(inputDto, cancellationToken);
            return Ok(result);
        }

        /// <summary>گزارش وضعیت پردازش و ارسال فایل‌ها با Query String</summary>
        /// <remarks>fromDateJalali و toDateJalali با قالب yyyy/MM/dd در Query String ارسال شوند. خروجی همان گزارش JSON روش POST است.</remarks>
        [HttpGet]
        [Route("get")]
        [ProducesResponseType(typeof(ApiResponseEnvelope<ReportOutput<CollectBillsDetailWithLastStepHeaderOutputDto, CollectBillsDetailWithLastStepDataOutputDto>>), StatusCodes.Status200OK)]
        public Task<IActionResult> GetFileByQuery([FromQuery] CollectBillsDetialReportInputDto inputDto, CancellationToken cancellationToken)
        {
            return GetFile(inputDto, cancellationToken);
        }

        /// <summary>دانلود فایل ZIP موجود با نام فایل</summary>
        /// <remarks>نام کامل فایل همراه پسوند zip در مسیر ارسال شود؛ می‌توان از FileName گزارش استفاده کرد. پاسخ موفق محتوای باینری ZIP است و باید به‌صورت blob خوانده شود. فایل ناموجود خطا برمی‌گرداند.</remarks>
        [HttpPost, HttpGet]
        [Route("download/{fileName}")]
        public FileStreamResult DownloadByFileName(string fileName, CancellationToken cancellationToken)
        {
            CollectBillsGetZipFileInfo zipFileInfo = _collectBillsService.CollectBillsDetailFileDownloadAsync(fileName, cancellationToken);
            if (!System.IO.File.Exists(zipFileInfo.FilePath))
            {
                throw new InvalidBillCommandException(ExceptionLiterals.NotFoundFolder);
            }

            FileStream fileStream = new FileStream(zipFileInfo.FilePath, FileMode.Open, FileAccess.Read, FileShare.Read);
            return File(fileStream, _zipContentType, zipFileInfo.FileName);
        }

        /// <summary>شروع پردازش و ارسال اطلاعات روز گذشته در پس‌زمینه</summary>
        /// <remarks>ورودی ندارد. پاسخ 200 بدون بدنه فقط ثبت کار در صف را نشان می‌دهد و به معنی اتمام ارسال نیست. وضعیت را از get پیگیری کنید. برای شروع عملیات از POST استفاده کنید.</remarks>
        [HttpPost]
        [Route("send-file")]
        [ProducesResponseType(StatusCodes.Status200OK)]
        public async Task<IActionResult> SendFile(CancellationToken cancellationToken)
        {
            await _collectBillsService.Initialize(DateTime.Now.AddDays(-1), cancellationToken);
            return Ok();
        }

        /// <summary>منسوخ: شروع ارسال با فاصله روز نسبت به امروز</summary>
        /// <remarks>در توسعه جدید استفاده نشود. day فاصله از امروز است: منفی یک یعنی دیروز و صفر یعنی امروز. پاسخ 200 بدون بدنه فقط ثبت کار در صف است. برای ارسال روز گذشته از send-file و برای دانلود تاریخ مشخص از file-create استفاده کنید؛ file-create عملیات ارسال را انجام نمی‌دهد.</remarks>
        [Obsolete("در توسعه جدید استفاده نشود؛ برای ارسال دیروز از send-file و برای دانلود تاریخ مشخص از file-create استفاده کنید.")]
        [HttpPost]
        [Route("send-file/{day}")]
        [ProducesResponseType(StatusCodes.Status200OK)]
        public async Task<IActionResult> SendFileByDay(int day, CancellationToken cancellationToken)
        {
            await _collectBillsService.Initialize(CollectBillsDate.FromOffset(day), cancellationToken);
            return Ok();
        }

        /// <summary>Queue one independent export per billing date (inclusive, at most 31 days).</summary>
        [HttpPost]
        [Route("send-file/by-date")]
        public async Task<IActionResult> SendFileByDate([FromBody] CollectBillsDateRangeInputDto input,
            [FromServices] ILogger<CollectBillsController> logger, CancellationToken cancellationToken)
        {
            DateTime from = CollectBillsDate.NotFuture(CollectBillsDate.Parse(input.FromDateJalali));
            DateTime to = CollectBillsDate.NotFuture(CollectBillsDate.Parse(input.ToDateJalali));
            int days = (to - from).Days + 1;
            if (days < 1 || days > 31)
                throw new InvalidBillCommandException("بازه ارسال باید بین ۱ تا ۳۱ روز باشد.");

            List<CollectBillsDateSendResult> results = new(days);
            for (int i = 0; i < days; i++)
            {
                cancellationToken.ThrowIfCancellationRequested();
                DateTime date = from.AddDays(i);
                string jalali = date.ToShortPersianDateString();
                try
                {
                    await _collectBillsService.Initialize(date, cancellationToken);
                    results.Add(new(jalali, "queued", null));
                }
                catch (IdempotentOperationInProgressException)
                {
                    results.Add(new(jalali, "conflict", "ارسال این تاریخ قبلاً ثبت شده است؛ وضعیت ارسال را بررسی کنید."));
                }
                catch (Exception exception) when (exception is not OperationCanceledException)
                {
                    logger.LogError(exception, "Unable to queue CollectBills for {BillDate}.", jalali);
                    results.Add(new(jalali, "failed", "ثبت ارسال با خطا مواجه شد؛ وضعیت ارسال را بررسی کنید."));
                }
            }
            return Ok(results);
        }

        //[HttpPost]
        //[Route("confirm")]
        //[ProducesResponseType(StatusCodes.Status200OK)]
        //public async Task<IActionResult> ConfirmFile(Guid groupingId, string fileId, string zipFileName, CancellationToken cancellationToken)
        //{
        //    await _collectBillsService.Confirm(groupingId, fileId, zipFileName);
        //    return Ok();
        //}
    }
}


