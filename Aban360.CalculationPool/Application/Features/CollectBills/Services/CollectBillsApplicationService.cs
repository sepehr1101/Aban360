using Aban360.CalculationPool.Domain.Constants;
using Aban360.CalculationPool.Domain.Features.Bill.Dtos.Commands;
using Aban360.CalculationPool.Domain.Features.Bill.Dtos.Queries;
using Aban360.CalculationPool.Domain.Features.Bill.Entities;
using Microsoft.Extensions.Options;
using Aban360.CalculationPool.Domain.Features.CollectBills.Inputs;
using Aban360.CalculationPool.Domain.Features.CollectBills.Outputs;
using Aban360.CalculationPool.Infrastructure.Providers.CollectBills.Contracts;
using Aban360.CalculationPool.Persistence.Features.Bill.Commands.Implementations;
using Aban360.CalculationPool.Persistence.Features.Bill.Queries.Contracts;
using Aban360.Common.Db.Constants.Literals;
using Aban360.Common.Exceptions;
using Aban360.Common.Literals;
using DNTPersianUtils.Core;
using Hangfire;
using System.IO.Compression;
using System.Runtime.InteropServices;
using System.Text;
using Aban360.ReportPool.Domain.Base;
using Aban360.Common.ApplicationUser;
using Aban360.Common.BaseEntities;

namespace Aban360.CalculationPool.Application.Features.CollectBills.Services
{
    public interface ICollectBillsApplicationService
    {
        CollectBillsGetZipFileInfo CollectBillsDetailFileDownloadAsync(string fileName, CancellationToken cancellationToken);
        Task<CollectBillsGetZipFileInfo> CollectBillsFileCreateAsync(string? reportDateJalali, IAppUser appUser, CancellationToken cancellationToken);
        Task<ReportOutput<CollectBillsDetailWithLastStepHeaderOutputDto, CollectBillsDetailWithLastStepDataOutputDto>> GetDetailWithLastStepAsync(CollectBillsDetialReportInputDto inputDto, CancellationToken cancellationToken);
        Task Initialize([Optional] DateTime? inputDateTime, CancellationToken cancellationToken);
        Task<CollectBillsGetZipFileInfo> CreateZip(ICollection<string> data, string fromDateJalali, string toDateJalali);
        Task CreateFile(Guid groupingId, string inputDateJalali);
        Task Upload(Guid groupingId, string zipFileName, string inputDateJalali);
        Task SetFileDetail(Guid groupingId, string fileId, string zipFileName, string inputDateJalali);
        Task Confirm(Guid groupingId, string fileId, string zipFileName);
    }

    public sealed class CollectBillsApplicationService : ICollectBillsApplicationService
    {
        private readonly ICollectBillsDetailQueryService _detailQueryService;
        private readonly IBackgroundJobClient _backgroundJobClient;
        private readonly ICollectBillsQueryService _collectBillsQueryService;
        private readonly ICollectBillsService _collectBillsService;
        private readonly ICollectBillsStepStore _stepStore;
        private readonly string _basePath;
        private readonly string _cityCode;

        public CollectBillsApplicationService(IBackgroundJobClient backgroundJobClient,
            ICollectBillsQueryService collectBillsQueryService, ICollectBillsService collectBillsService,
            ICollectBillsDetailQueryService detailQueryService, ICollectBillsStepStore stepStore, IOptions<CollectBillsOptions> options)
        {
            _backgroundJobClient = backgroundJobClient ?? throw new ArgumentNullException(nameof(backgroundJobClient));
            _collectBillsQueryService = collectBillsQueryService ?? throw new ArgumentNullException(nameof(collectBillsQueryService));
            _collectBillsService = collectBillsService ?? throw new ArgumentNullException(nameof(collectBillsService));
            _detailQueryService = detailQueryService ?? throw new ArgumentNullException(nameof(detailQueryService));
            _stepStore = stepStore ?? throw new ArgumentNullException(nameof(stepStore));
            CollectBillsOptions settings = options.Value;
            _basePath = Path.GetFullPath(string.IsNullOrWhiteSpace(settings.FolderPath) ? DirectoryLiterals.CollectBillsFolderPath : settings.FolderPath);
            _cityCode = settings.CityCode ?? string.Empty;
        }

        [AutomaticRetry(Attempts = 0)]
        public async Task Initialize(DateTime? inputDateTime, CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            DateTime date = CollectBillsDate.NotFuture(inputDateTime ?? DateTime.Today.AddDays(-1));
            string dateJalali = date.ToShortPersianDateString();
            // Stable identity for a billing day, including concurrent manual and daily requests.
            Guid groupingId = new(System.Security.Cryptography.SHA256.HashData(Encoding.UTF8.GetBytes("Aban360.CollectBills:" + dateJalali))[..16]);
            int id = await _stepStore.StartAsync(new(groupingId, (int)CollectBillStepEnum.Initialize, DateTime.Now, null, dateJalali), cancellationToken);
            await ExecuteStep(id, null, () =>
            {
                return Task.FromResult((FileName: (string?)null, Description: $"تاریخ قبوض: {dateJalali}", Next: (Action?)(() => _backgroundJobClient.Enqueue(() => CreateFile(groupingId, dateJalali)))));
            }, retryBeforeUpload: true);
        }

        [AutomaticRetry(Attempts = 0)]
        public async Task CreateFile(Guid groupingId, string inputDateJalali)
        {
            int id = await StartStep(groupingId, CollectBillStepEnum.CreateZip);
            await ExecuteStep(id, null, async () =>
            {
                List<string> rows = await GetRows(inputDateJalali);
                if (rows.Count == 0)
                    return (null, $"{CollectBillsStepClaimPolicy.RetryMarker} هیچ قبض واجد شرایطی برای تاریخ {inputDateJalali} یافت نشد؛ فایلی ارسال نشد.", null);

                CollectBillsGetZipFileInfo zip = await CreateZip(rows, inputDateJalali, inputDateJalali);
                return (zip.FileName, string.Format(ExceptionLiterals.CollectBillsCreateZipFile, zip.FileName, rows.Count), () => _backgroundJobClient.Enqueue(() => Upload(groupingId, zip.FileName, inputDateJalali)));
            }, retryBeforeUpload: true);
        }

        [AutomaticRetry(Attempts = 0)]
        public async Task Upload(Guid groupingId, string zipFileName, string inputDateJalali)
        {
            int id = await StartStep(groupingId, CollectBillStepEnum.Upload, zipFileName);
            await ExecuteStep(id, zipFileName, async () =>
            {
                CollectBillsUploadInputDto input = await GetUploadInputDto(zipFileName);
                CollectBillsOutputDto<CollectBillsUploadOutputDto> result = await _collectBillsService.Upload(input);
                EnsureSuccess(result, "Upload");
                string fileId = result.Result?.FileID ?? string.Empty;
                if (string.IsNullOrWhiteSpace(fileId))
                    throw new InvalidOperationException("Upload returned success without a file ID; reconcile before retrying.");
                string description = string.Format(ExceptionLiterals.CollectBillsSuccessUploadedFileLog, fileId, string.Empty);
                return (zipFileName, description, () => _backgroundJobClient.Enqueue(() => SetFileDetail(groupingId, fileId, zipFileName, inputDateJalali)));
            });
        }

        [AutomaticRetry(Attempts = 0)]
        public async Task SetFileDetail(Guid groupingId, string fileId, string zipFileName, string inputDateJalali)
        {
            int id = await StartStep(groupingId, CollectBillStepEnum.AssingUploadedFile, zipFileName, fileId);
            await ExecuteStep(id, zipFileName, async () =>
            {
                Aban360.Common.Timing.ConvertDate.JalaliToDateTime(inputDateJalali, true);
                int year = int.Parse(inputDateJalali[..4], System.Globalization.CultureInfo.InvariantCulture);
                int month = int.Parse(inputDateJalali.Substring(5, 2), System.Globalization.CultureInfo.InvariantCulture);
                CollectBillsAssignUploadedFileInputDto input = new(fileId, year.ToString(), month.ToString(), $"قبوض تاریخ {inputDateJalali}");
                CollectBillsOutputDto<CollectBillsAssignUploadedFileOutputDto> result = await _collectBillsService.AssignUploadedFile(input);
                EnsureSuccess(result, "AssignUploadedFile");
                string description = string.Format(ExceptionLiterals.CollectBillsAssignUploadedFileSeccessLog, fileId, input.FileYear, input.FileCycle, result.Code, string.Empty);
                return (zipFileName, description, () => _backgroundJobClient.Schedule(() => Confirm(groupingId, fileId, zipFileName), TimeSpan.FromMinutes(30)));
            }, $"FileID={fileId}");
        }

        [AutomaticRetry(Attempts = 0)]
        public async Task Confirm(Guid groupingId, string fileId, string zipFileName)
        {
            int id = await StartStep(groupingId, CollectBillStepEnum.Confirm, zipFileName, fileId);
            await ExecuteStep(id, zipFileName, async () =>
            {
                CollectBillsOutputDto<CollectBillsConfirmFileOutputDto> result = await _collectBillsService.ConfirmFileBills(new(fileId));
                EnsureSuccess(result, "Confirm");
                string description = string.Format(ExceptionLiterals.CollectBillsConfirmSuccessLog, fileId, result.Code, string.Empty);
                if (result.Result is not null)
                    description += $" BillCount={result.Result.BillCount}; CorrectBillCount={result.Result.CorrectBillCount}; WarningBillCount={result.Result.WarningBillCount}";
                return (zipFileName, description, null);
            }, $"FileID={fileId}");
        }

        private static void EnsureSuccess<T>(CollectBillsOutputDto<T>? response, string operation)
        {
            if (response is null || response.Code != (int)CollectBillsResponseStatusEnum.Success || response.IsSuccess == false)
            {
                InvalidOperationException error = new($"CollectBills {operation} failed; response code: {response?.Code.ToString() ?? "missing"}.");
                error.Data["CollectBillsResponseCode"] = response?.Code.ToString() ?? "missing";
                throw error;
            }
        }

        private Task<int> StartStep(Guid groupingId, CollectBillStepEnum step, string? fileName = null, string? fileId = null) =>
            _stepStore.StartAsync(new(groupingId, (int)step, DateTime.Now, null, fileId ?? string.Empty) { FileName = fileName });

        private Task FinishStep(int id, string? fileName, string description) =>
            _stepStore.FinishAsync(new(id, fileName, description, DateTime.Now));

        private async Task ExecuteStep(int id, string? fileName, Func<Task<(string? FileName, string Description, Action? Next)>> action, string? context = null, bool retryBeforeUpload = false)
        {
            string? completedDescription = null;
            try
            {
                (string? resultFileName, string description, Action? next) = await action();
                fileName = resultFileName;
                completedDescription = description;
                await FinishStep(id, fileName, description);
                next?.Invoke();
            }
            catch (Exception exception)
            {
                try
                {
                    string? responseCode = exception.Data["CollectBillsResponseCode"] as string;
                    if (exception is HttpRequestException httpException && httpException.StatusCode.HasValue)
                        responseCode = ((int)httpException.StatusCode.Value).ToString();
                    await FinishStep(id, fileName, $"{(retryBeforeUpload ? CollectBillsStepClaimPolicy.RetryMarker + " " : string.Empty)}{context} {completedDescription} {responseCode} خطا در اجرای مرحله ({exception.GetType().Name}). پیش از ارسال مجدد نتیجه بررسی شود.");
                }
                catch (Exception logException)
                {
                    throw new AggregateException("CollectBills step and audit update both failed.", exception, logException);
                }
                throw;
            }
        }

        private async Task<List<string>> GetRows(string dateJalali, CancellationToken cancellationToken = default)
        {
            CollectBillsDate.Parse(dateJalali);
            IEnumerable<CollectBillsDataDto> rows = await _collectBillsQueryService.Get(new(dateJalali, dateJalali), cancellationToken);
            return rows.Select(row => row.Row).ToList();
        }

        public async Task<CollectBillsGetZipFileInfo> CreateZip(ICollection<string> data, string fromDateJalali, string toDateJalali)
        {
            Aban360.Common.Timing.ConvertDate.JalaliToDateTime(fromDateJalali, true);
            Directory.CreateDirectory(_basePath);
            string baseName = $"{fromDateJalali.Replace("/", "")}-{DateTime.Now:HH-mm-ss}-{Guid.NewGuid().ToString("N")[..12]}-CollectBills";
            string zipName = baseName + ".zip";
            string zipPath = Path.Combine(_basePath, zipName);
            string temporaryPath = zipPath + ".tmp";
            try
            {
                using (ZipArchive archive = ZipFile.Open(temporaryPath, ZipArchiveMode.Create))
                {
                    ZipArchiveEntry entry = archive.CreateEntry(baseName + ".txt");
                    using StreamWriter writer = new(entry.Open(), new UTF8Encoding(true));
                    foreach (string row in data)
                    {
                        string normalized = row?.Replace("\r", "").Replace("\n", "") ?? string.Empty;
                        if (string.IsNullOrWhiteSpace(normalized))
                            throw new InvalidOperationException("CollectBills export contains a blank row.");
                        await writer.WriteLineAsync(normalized);
                    }
                }
                File.Move(temporaryPath, zipPath);
                return new(zipPath, zipName);
            }
            finally
            {
                File.Delete(temporaryPath);
            }
        }

        private string ResolveZipPath(string fileName)
        {
            if (string.IsNullOrWhiteSpace(fileName) || fileName != Path.GetFileName(fileName) ||
                fileName.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0 ||
                !string.Equals(Path.GetExtension(fileName), ".zip", StringComparison.OrdinalIgnoreCase))
                throw new InvalidBillCommandException(ExceptionLiterals.NotFoundFile);
            return Path.Combine(_basePath, fileName);
        }

        private async Task<CollectBillsUploadInputDto> GetUploadInputDto(string zipFileName)
        {
            string path = ResolveZipPath(zipFileName);
            if (!File.Exists(path))
                throw new InvalidBillCommandException(ExceptionLiterals.NotFoundFile);
            return new(Convert.ToBase64String(await File.ReadAllBytesAsync(path)), Path.GetExtension(path), Path.GetFileNameWithoutExtension(path), _cityCode);
        }

        public CollectBillsGetZipFileInfo CollectBillsDetailFileDownloadAsync(string fileName, CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            return new(ResolveZipPath(fileName), fileName);
        }

        public async Task<CollectBillsGetZipFileInfo> CollectBillsFileCreateAsync(string? reportDateJalali, IAppUser appUser, CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            CollectBillsDate.NotFuture(CollectBillsDate.Parse(reportDateJalali));
            List<string> rows = await GetRows(reportDateJalali!, cancellationToken);
            cancellationToken.ThrowIfCancellationRequested();
            return await CreateZip(rows, reportDateJalali!, reportDateJalali!);
        }

        public async Task<ReportOutput<CollectBillsDetailWithLastStepHeaderOutputDto, CollectBillsDetailWithLastStepDataOutputDto>> GetDetailWithLastStepAsync(CollectBillsDetialReportInputDto inputDto, CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            List<CollectBillsDetailWithLastStepDataOutputDto> data = (await _detailQueryService.Get(inputDto)).ToList();
            CollectBillsDetailWithLastStepHeaderOutputDto header = new() { Title = ReportLiterals.CollectBillsReport, RecordCount = data.Count };
            return new(ReportLiterals.CollectBillsReport, header, data);
        }
    }
}


