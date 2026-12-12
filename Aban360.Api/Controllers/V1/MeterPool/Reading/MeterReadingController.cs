using Aban360.Common.Categories.ApiResponse;
using Aban360.Common.Extensions;
using Aban360.MeterPool.Domain.Features.Reading.Dtos.Queries;
using Microsoft.AspNetCore.Mvc;
using Aban360.MeterPool.Domain.Features.Reading.Dtos.Commands;
using Aban360.MeterPool.Application.Features.Reading.Services;
using System.IO.Compression;
using Aban360.CalculationPool.Domain.Features.MeterReading.Dtos.Commands;
using Aban360.CalculationPool.Domain.Features.MeterReading.Dtos.Queries;
using Aban360.Common.BaseEntities;

namespace Aban360.Api.Controllers.V1.MeterPool.Reading
{
    [Route("v1/meter-reading")]
    public class MeterReadingController : BaseController
    {
        private const long MaxBackupSize = 25 * 1024 * 1024;
        private const long MaxBackupRequestSize = MaxBackupSize + 1024 * 1024;
        private readonly IReadingListService _readingListService;
        public MeterReadingController(IReadingListService readingListService)
        {
            _readingListService = readingListService;
            _readingListService.NotNull(nameof(readingListService));
        }

        [Route("generate-list")]
        [HttpPost]
        [ProducesResponseType(typeof(ApiResponseEnvelope<GenerateReadingListOutputDto>), StatusCodes.Status200OK)]
        public async Task<IActionResult> GenerateList([FromBody] GenerateReadingListInputDto inputDto, CancellationToken cancellationToken)
        {
            GenerateReadingListOutputDto result = await _readingListService.GenerateAsync(inputDto, CurrentUser, cancellationToken);
            return Ok(result);
        }

        [Route("load")]
        [HttpPost, HttpGet]
        [ProducesResponseType(typeof(ApiResponseEnvelope<ReaderCartableOutputDto>), StatusCodes.Status200OK)]
        public async Task<IActionResult> LoadList(CancellationToken cancellationToken)
        {
            ReaderCartableOutputDto result = await _readingListService.GetReaderCartableAsync(CurrentUser, cancellationToken);
            return Ok(result);
        }

        [Route("offload")]
        [HttpPost]
        [ProducesResponseType(typeof(ApiResponseEnvelope<IEnumerable<MeterReadingListOffLoadInputDto>>), StatusCodes.Status200OK)]
        public async Task<IActionResult> OffLoadList(IEnumerable<MeterReadingListOffLoadInputDto> inputDto, CancellationToken cancellationToken)
        {
            await _readingListService.OffloadAsync(inputDto, CurrentUser, cancellationToken);
            return Ok(inputDto);
        }

        [Route("android-backup")]
        [HttpPost]
        [Consumes("multipart/form-data")]
        [RequestSizeLimit(MaxBackupRequestSize)]
        [RequestFormLimits(MultipartBodyLengthLimit = MaxBackupRequestSize)]
        [ProducesResponseType(typeof(ApiResponseEnvelope<string>), StatusCodes.Status200OK)]
        [ProducesResponseType(typeof(ApiResponseEnvelope<object>), StatusCodes.Status400BadRequest)]
        public async Task<IActionResult> UploadAndroidBackup(
            IFormFile file,
            [FromServices] IWebHostEnvironment environment,
            CancellationToken cancellationToken)
        {
            if (file.Length == 0 || !string.Equals(Path.GetExtension(file.FileName), ".zip", StringComparison.OrdinalIgnoreCase))
            {
                return ClientError("فایل بکاپ باید یک فایل ZIP با محتوای معتبر باشد.");
            }

            if (file.Length > MaxBackupSize)
            {
                return ClientError("حجم فایل بکاپ نباید بیشتر از ۲۵ مگابایت باشد.");
            }

            await using Stream upload = file.OpenReadStream();
            try
            {
                using ZipArchive archive = new ZipArchive(upload, ZipArchiveMode.Read, leaveOpen: true);
                _ = archive.Entries.Count;
            }
            catch (InvalidDataException)
            {
                return ClientError("ساختار فایل ZIP بکاپ معتبر نیست.");
            }

            upload.Position = 0;
            string directory = Path.Combine(environment.ContentRootPath, "AppData", "AndroidBackup");
            Directory.CreateDirectory(directory);
            string fileName = $"{CurrentUser.UserId}_{DateTime.UtcNow:yyyyMMddHHmmss}_{Guid.NewGuid():N}.zip";
            string destinationPath = Path.Combine(directory, fileName);
            string temporaryPath = destinationPath + ".upload";

            FileStream destination = new FileStream(temporaryPath, FileMode.CreateNew, FileAccess.Write, FileShare.None, 81920, useAsync: true);
            try
            {
                await using (destination)
                {
                    await upload.CopyToAsync(destination, cancellationToken);
                    await destination.FlushAsync(cancellationToken);
                }

                cancellationToken.ThrowIfCancellationRequested();
                System.IO.File.Move(temporaryPath, destinationPath);
            }
            catch
            {
                System.IO.File.Delete(temporaryPath);
                throw;
            }

            return Ok(fileName);
        }

        [Route("finish")]
        [HttpPost]
        [ProducesResponseType(typeof(ApiResponseEnvelope<long>), StatusCodes.Status200OK)]
        public async Task<IActionResult> Finish(long trackNumber, CancellationToken cancellationToken)
        {
            await _readingListService.FinishAsync(trackNumber, CurrentUser, cancellationToken);
            return Ok(trackNumber);
        }

        [Route("finish/{trackNumber}")]
        [HttpGet]
        [ProducesResponseType(typeof(ApiResponseEnvelope<long>), StatusCodes.Status200OK)]
        public async Task<IActionResult> FinsihByQuery(long trackNumber, CancellationToken cancellationToken)
        {
            await _readingListService.FinishAsync(trackNumber, CurrentUser, cancellationToken);
            return Ok(trackNumber);
        }

        [Route("generate-bill/{boundId}")]
        [HttpGet]
        [ProducesResponseType(typeof(ApiResponseEnvelope<ReportOutput<MeterReadingDetailHeaderOutputDto, MeterReadingDetailCreateDto>>), StatusCodes.Status200OK)]
        public async Task<IActionResult> GenerateBill(Guid boundId, CancellationToken cancellationToken)
        {
            ReportOutput<MeterReadingDetailHeaderOutputDto, MeterReadingDetailCreateDto> result = await _readingListService.GenerateBillAsync(boundId, CurrentUser, cancellationToken);
            return Ok(result);
        }
    }
}
