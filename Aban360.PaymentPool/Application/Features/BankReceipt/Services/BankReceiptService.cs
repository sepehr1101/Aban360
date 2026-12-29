using Aban360.Common.Exceptions;
using Aban360.PaymentPool.Application.Features.BankReceipt.Contracts;
using Aban360.PaymentPool.Domain.Features.BankReceipt.Dto;
using Aban360.PaymentPool.Persistence.Features.BankReceipt.Contracts;
using Aban360.PaymentPool.Application.Features.BankReceipt.Implementations;
using System.Security.Cryptography;
using Aban360.PaymentPool.Domain.Features.BankReceipt.Entities;

namespace Aban360.PaymentPool.Application.Features.BankReceipt.Services
{
    public interface IBankReceiptService
    {
        Task<BankReceiptDeleteResultDto> BankReceiptDeleteAsync(BankReceiptDeleteInputDto input, Guid userId, CancellationToken cancellationToken);
        Task<Guid> BankReceiptFlowUploadAsync(Stream stream, string fileName, short bankId, Guid userId, string username, CancellationToken cancellationToken);
        Task<IReadOnlyList<BankReceiptFileListItemDto>> BankReceiptFlowListAsync(Guid userId, int page, int pageSize, CancellationToken cancellationToken);
        Task<BankReceiptDisplayDto> BankReceiptFlowValidateAsync(Guid id, Guid userId, CancellationToken cancellationToken);
        Task<BankReceiptDisplayDto> BankReceiptFlowDisplayAsync(Guid id, Guid userId, CancellationToken cancellationToken);
        Task<BankReceiptReconcileDto> BankReceiptFlowReconcileAsync(Guid id, Guid userId, CancellationToken cancellationToken);
        Task<int?> BankReceiptFlowConfirmAsync(Guid id, Guid userId, BankReceiptConfirmDto input, CancellationToken cancellationToken);
        Task<BankReceiptDiscrepancyReportDto> BankReceiptDiscrepancyReportAsync(BankReceiptDiscrepancyReportInputDto input, Guid userId, CancellationToken cancellationToken);
        Task BankReceiptDiscrepancyDescribeAsync(Guid importId, int lineNumber, BankReceiptDiscrepancyDescriptionDto input, Guid userId, CancellationToken cancellationToken);
        Task BankReceiptDiscrepancyResolveAsync(Guid importId, int lineNumber, string description, Stream? image, Guid userId, CancellationToken cancellationToken);
        Task<BankReceiptDiscrepancyAttachment?> BankReceiptDiscrepancyGetAttachmentAsync(Guid importId, int lineNumber, Guid userId, CancellationToken cancellationToken);
        Task<IReadOnlyCollection<BankReceiptBankDto>> BankReceiptBankGetAllAsync(CancellationToken cancellationToken);
    }

    internal sealed class BankReceiptService : IBankReceiptService
    {
        private readonly IBankReceiptDeleteRepository _repository;
        private readonly IBankReceiptBankQueryService _banks;
        public const int _BankReceiptFlowMaxFileSize = 10 * 1024 * 1024;
        private readonly IBankReceiptImportRepository _bankReceiptBankReceiptFlowrepository;
        private readonly IBankReceiptParser _parser;
        private readonly IEnumerable<IBankReceiptReconciliationService> _reconciliationServices;
        private readonly IBankReceiptDiscrepancyRepository _bankReceiptBankReceiptDiscrepancyrepository;
        public BankReceiptService(IBankReceiptDeleteRepository repository, IBankReceiptBankQueryService banks, IBankReceiptImportRepository bankReceiptFlowrepository, IBankReceiptParser parser, IEnumerable<IBankReceiptReconciliationService> reconciliationServices, IBankReceiptDiscrepancyRepository bankReceiptDiscrepancyrepository)
        {
            _repository = repository;
            _banks = banks;
            _bankReceiptBankReceiptFlowrepository = bankReceiptFlowrepository;
            _parser = parser;
            _reconciliationServices = reconciliationServices;
            _bankReceiptBankReceiptDiscrepancyrepository = bankReceiptDiscrepancyrepository;
        }

        public async Task<BankReceiptDeleteResultDto> BankReceiptDeleteAsync(BankReceiptDeleteInputDto input, Guid userId, CancellationToken cancellationToken)
        {
            if (input.BankId <= 0)
                throw new BaseException("شناسه بانک معتبر نیست.");
            var range = BankReceiptDateRange.Get(input.UploadDate, input.UploadDate);
            cancellationToken.ThrowIfCancellationRequested();
            var bank = await _banks.Get(input.BankId);
            if (bank == null)
                throw new BaseException("بانک انتخاب‌شده یافت نشد.");
            return await _repository.Delete(bank.Id, range.FromUtc, range.ToUtcExclusive, userId, cancellationToken);
        }

        public async Task<Guid> BankReceiptFlowUploadAsync(Stream stream, string fileName, short bankId, Guid userId, string username, CancellationToken cancellationToken)
        {
            var bank = await _banks.Get(bankId);
            using var buffer = new MemoryStream();
            var chunk = new byte[81920];
            int read;
            while ((read = await stream.ReadAsync(chunk, cancellationToken)) != 0)
            {
                if (buffer.Length + read > _BankReceiptFlowMaxFileSize)
                    throw new BaseException("حجم فایل بیشتر از ۱۰ مگابایت است.");
                await buffer.WriteAsync(chunk.AsMemory(0, read), cancellationToken);
            }

            if (buffer.Length == 0)
                throw new BaseException("فایل خالی است.");
            byte[] content = buffer.ToArray();
            BankReceiptImport validation = new() { FileName = Path.GetFileName(fileName), Content = content };
            _parser.Parse(validation, bank.CentralBankCode, bank._3Char ?? string.Empty);
            EnsureFileStructure(validation);

            var import = new BankReceiptImport
            {
                Id = Guid.NewGuid(),
                UserId = userId,
                Username = username,
                BankId = bankId,
                BankName = bank.BankName,
                FileName = validation.FileName,
                Content = content,
                FileHash = Convert.ToHexString(SHA256.HashData(content)),
                CreatedAt = DateTime.UtcNow
            };
            await _bankReceiptBankReceiptFlowrepository.Create(import, cancellationToken);
            return import.Id;
        }

        public async Task<IReadOnlyList<BankReceiptFileListItemDto>> BankReceiptFlowListAsync(Guid userId, int page, int pageSize, CancellationToken cancellationToken)
        {
            if (page < 1 || pageSize is < 1 or > 200)
                throw new BaseException("شماره صفحه باید مثبت و اندازه صفحه بین ۱ و ۲۰۰ باشد.");
            IReadOnlyList<BankReceiptFileListItemDto> files = await _bankReceiptBankReceiptFlowrepository.List(userId, page, pageSize, cancellationToken);
            foreach (BankReceiptFileListItemDto file in files)
                file.UploadedAtJalali = BankReceiptDateRange.FormatUploadDateTime(file.UploadedAt);
            return files;
        }

        public async Task<BankReceiptDisplayDto> BankReceiptFlowValidateAsync(Guid id, Guid userId, CancellationToken cancellationToken)
        {
            var import = await _bankReceiptBankReceiptFlowrepository.Get(id, userId, cancellationToken);
            BankReceiptFlowEnsureUndecided(import);
            int version = import.Version;
            await BankReceiptFlowParse(import);
            import.Status = BankReceiptImportStatus.Validated;
            BankReceiptFlowSetExclusionReasons(import);
            await _bankReceiptBankReceiptFlowrepository.Save(import, version, cancellationToken);
            return BankReceiptFlowToDisplay(import);
        }

        public async Task<BankReceiptDisplayDto> BankReceiptFlowDisplayAsync(Guid id, Guid userId, CancellationToken cancellationToken) => BankReceiptFlowToDisplay(await _bankReceiptBankReceiptFlowrepository.Get(id, userId, cancellationToken));
        public async Task<BankReceiptReconcileDto> BankReceiptFlowReconcileAsync(Guid id, Guid userId, CancellationToken cancellationToken)
        {
            BankReceiptImport import = await BankReceiptTimeout.RunAsync("Atlas / خواندن فایل وصول (BankReceiptImport)",
                () => _bankReceiptBankReceiptFlowrepository.Get(id, userId, cancellationToken));
            BankReceiptFlowEnsureUndecided(import);
            if (import.Status == BankReceiptImportStatus.Uploaded)
                throw new BaseException("ابتدا صحت‌سنجی فایل را اجرا کنید.");
            int version = import.Version;
            await BankReceiptFlowParse(import);
            var candidates = import.Rows.Where(r => r.Issues.Count == 0).ToArray();
            IReadOnlyDictionary<int, BankReceiptMatch> matches = await ReconcileRows(candidates, cancellationToken);
            foreach (var row in candidates)
            {
                if (!matches.TryGetValue(row.LineNumber, out var match))
                    row.Issues.Add(new("ReconciliationPending", "نتیجه شناسایی مشترک و شهر در دسترس نیست.", row.LineNumber));
                else
                {
                    row.Issues.AddRange(match.Issues.Select(i => i with { LineNumber = row.LineNumber }));
                    row.IsMatched = row.Issues.Count == 0;
                }
            }

            await BankReceiptFlowMarkDuplicates(candidates, cancellationToken);
            import.Status = BankReceiptImportStatus.Reconciled;
            BankReceiptFlowSetExclusionReasons(import);
            await BankReceiptTimeout.RunAsync("Atlas / ذخیره نتیجه مغایرت‌گیری",
                () => _bankReceiptBankReceiptFlowrepository.Save(import, version, cancellationToken));
            return new(import.Version, import.DataRowCount, import.DataRowCount - import.Rows.Count + import.Rows.Count(r => r.Issues.Count != 0), import.Rows)
            {
                CanConfirm = BankReceiptFlowReady(import)
            };
        }

        public async Task<int?> BankReceiptFlowConfirmAsync(Guid id, Guid userId, BankReceiptConfirmDto input, CancellationToken cancellationToken)
        {
            var import = await _bankReceiptBankReceiptFlowrepository.Get(id, userId, cancellationToken);
            // Retrying confirmation after a successful commit returns the same result.
            if (input.Confirmed && import.Status == BankReceiptImportStatus.Committed)
                return import.UploaderId;
            if (!input.Confirmed && import.Status == BankReceiptImportStatus.Rejected)
                return null;
            BankReceiptFlowEnsureUndecided(import);
            if (import.Version != input.Version)
                throw new BaseException("نسخه اطلاعات تغییر کرده است. پیش‌نمایش را دوباره دریافت کنید.");
            if (import.Status != BankReceiptImportStatus.Reconciled)
                throw new BaseException("ابتدا تطبیق وصولی‌ها را اجرا کنید.");
            if (!input.Confirmed)
            {
                import.Status = BankReceiptImportStatus.Rejected;
                await _bankReceiptBankReceiptFlowrepository.Save(import, input.Version, cancellationToken);
                return null;
            }

            BankReceiptFlowSetExclusionReasons(import);
            if (!BankReceiptFlowReady(import))
                throw new BaseException("ردیف قابل ثبت وجود ندارد، فایل خطای ساختاری دارد یا باید تطبیق وصولی‌ها مجدداً انجام شود.");
            BankReceiptRow[] eligible = import.Rows.Where(row => row.CanPost).ToArray();
            IReadOnlyDictionary<int, BankReceiptMatch> matches = await ReconcileRows(eligible, cancellationToken);
            foreach (BankReceiptRow row in eligible)
            {
                if (!matches.TryGetValue(row.LineNumber, out BankReceiptMatch? match))
                    row.Issues.Add(new("ReconciliationPending", "نتیجه مغایرت‌گیری در دسترس نیست.", row.LineNumber));
                else if (match.Issues.Count > 0)
                    row.Issues.AddRange(match.Issues);

            }

            await BankReceiptFlowMarkDuplicates(eligible, cancellationToken);
            BankReceiptFlowSetExclusionReasons(import);
            if (eligible.Any(row => !row.CanPost))
            {
                await _bankReceiptBankReceiptFlowrepository.Save(import, input.Version, cancellationToken);
                throw new BaseException("نتیجه مغایرت‌گیری تغییر کرده است. نتیجه را دوباره بررسی کنید.");
            }

            return await _bankReceiptBankReceiptFlowrepository.Commit(import, input.Version, cancellationToken);
        }

        private async Task<IReadOnlyDictionary<int, BankReceiptMatch>> ReconcileRows(
            BankReceiptRow[] rows, CancellationToken cancellationToken)
        {
            if (rows.Length == 0)
                return new Dictionary<int, BankReceiptMatch>();

            IBankReceiptReconciliationService[] services = _reconciliationServices.ToArray();
            if (services.Length > 1)
                throw new BaseException("بیش از یک سرویس مغایرت‌گیری ثبت شده است.");

            return services.Length == 1
                ? await BankReceiptTimeout.RunAsync($"تطبیق مشترک و شهر ({rows.Length} رکورد)",
                    () => services[0].Reconcile(rows, cancellationToken))
                : new Dictionary<int, BankReceiptMatch>();
        }

        private async Task BankReceiptFlowParse(BankReceiptImport import)
        {
            var bank = await BankReceiptTimeout.RunAsync("Atlas / خواندن اطلاعات بانک (Bank)", () => _banks.Get(import.BankId));
            _parser.Parse(import, bank.CentralBankCode, bank._3Char ?? string.Empty);
            EnsureFileStructure(import);
        }

        private static void EnsureFileStructure(BankReceiptImport import)
        {
            if (!import.HasBlockingFileIssues)
                return;

            BankReceiptIssue? issue = import.Issues.FirstOrDefault(BankReceiptImport.IsBlockingFileIssue);
            if (issue?.LineNumber is int lineNumber)
                throw new BaseException($"خطا در ساختار فایل وصول بانکی، سطر {lineNumber}: {issue.Message}");

            throw new BaseException(issue?.Message ?? "فایل وصول بانکی فاقد سربرگ معتبر یا سطر پرداخت است.");
        }

        private async Task BankReceiptFlowMarkDuplicates(IEnumerable<BankReceiptRow> rows, CancellationToken cancellationToken)
        {
            BankReceiptRow[] candidates = rows.Where(r => r.Hash.Length != 0 && r.CanPost).ToArray();
            if (candidates.Length == 0) return;
            IReadOnlySet<string> hashes = await BankReceiptTimeout.RunAsync("Atlas / کنترل پرداخت تکراری",
                () => _bankReceiptBankReceiptFlowrepository.FindCommittedPayments(candidates, cancellationToken));
            foreach (BankReceiptRow row in candidates.Where(r => hashes.Contains(r.Hash)))
            {
                row.Issues.Add(new("AlreadyPaid", "این پرداخت قبلاً در سامانه ثبت شده است.", row.LineNumber));
                row.IsMatched = false;
            }
        }

        private static void BankReceiptFlowSetExclusionReasons(BankReceiptImport import)
        {
            foreach (var row in import.Rows)
            {
                row.Issues = row.Issues.Select(i => BankReceiptIssueCatalog.Normalize(i, row.LineNumber)).ToList();
                row.ExclusionReasons = row.Issues.Concat(import.Issues.Where(i => (i.LineNumber == null && i.Code is not ("Count" or "Total")) || i.LineNumber == 1 || i.LineNumber == row.LineNumber)).Select(i => BankReceiptIssueCatalog.Normalize(i, row.LineNumber)).DistinctBy(i => i.Code).ToList();
            }
        }

        private static void BankReceiptFlowEnsureUndecided(BankReceiptImport import)
        {
            if (import.Status is BankReceiptImportStatus.Committed or BankReceiptImportStatus.Rejected)
                throw new BaseException("تصمیم نهایی فایل قبلاً ثبت شده است.");
        }

        private static bool BankReceiptFlowReady(BankReceiptImport import) => import.Status == BankReceiptImportStatus.Reconciled && !import.HasBlockingFileIssues && import.Rows.Any(r => r.CanPost);
        private static BankReceiptDisplayDto BankReceiptFlowToDisplay(BankReceiptImport import)
        {
            BankReceiptFlowSetExclusionReasons(import);
            // Reservoir sampling gives every payment the same chance of appearing in the preview.
            var sample = import.Rows.Take(10).ToList();
            for (int i = 10; i < import.Rows.Count; i++)
            {
                int index = RandomNumberGenerator.GetInt32(i + 1);
                if (index < 10)
                    sample[index] = import.Rows[i];
            }

            return new()
            {
                Id = import.Id,
                Version = import.Version,
                FileName = import.FileName,
                BankName = import.BankName,
                Status = import.Status,
                Header = import.Header,
                ActualRecordCount = import.DataRowCount,
                ActualAmount = import.Rows.Sum(r => r.Amount),
                InvalidRecordCount = import.DataRowCount - import.Rows.Count + import.Rows.Count(r => r.Issues.Count != 0),
                ExcludedRecordCount = import.Rows.Count(r => r.IsExcluded),
                CanConfirm = BankReceiptFlowReady(import),
                Issues = import.Issues,
                SampleRows = sample
            };
        }

        public async Task<BankReceiptDiscrepancyReportDto> BankReceiptDiscrepancyReportAsync(BankReceiptDiscrepancyReportInputDto input, Guid userId, CancellationToken cancellationToken)
        {
            var range = BankReceiptDateRange.Get(input.FromDate, input.ToDate);
            if (input.PageNumber < 1 || input.PageSize < 1 || input.PageSize > 200 || (long)(input.PageNumber - 1) * input.PageSize > int.MaxValue)
                throw new BaseException("شماره صفحه یا اندازه صفحه معتبر نیست؛ حداکثر اندازه صفحه ۲۰۰ است.");
            var result = await _bankReceiptBankReceiptDiscrepancyrepository.Report(range.FromUtc, range.ToUtcExclusive, userId, input.PageNumber, input.PageSize, input.HasDescription, input.IsActive, cancellationToken);
            foreach (var item in result.Items)
                item.Reasons = item.Reasons.Select(i => BankReceiptIssueCatalog.Normalize(i, item.LineNumber)).ToList();
            return result;
        }

        public Task BankReceiptDiscrepancyDescribeAsync(Guid importId, int lineNumber, BankReceiptDiscrepancyDescriptionDto input, Guid userId, CancellationToken cancellationToken)
        {
            string description = ValidateDiscrepancyDescription(lineNumber, input.Description);
            return _bankReceiptBankReceiptDiscrepancyrepository.Describe(importId, lineNumber, description, userId, cancellationToken);
        }

        public async Task BankReceiptDiscrepancyResolveAsync(Guid importId, int lineNumber, string description, Stream? image, Guid userId, CancellationToken cancellationToken)
        {
            string text = ValidateDiscrepancyDescription(lineNumber, description);
            BankReceiptDiscrepancyAttachment? attachment = image == null ? null : await BankReceiptDiscrepancyImage.Read(image, cancellationToken);
            await _bankReceiptBankReceiptDiscrepancyrepository.Resolve(importId, lineNumber, text, attachment, userId, cancellationToken);
        }

        public Task<BankReceiptDiscrepancyAttachment?> BankReceiptDiscrepancyGetAttachmentAsync(Guid importId, int lineNumber, Guid userId, CancellationToken cancellationToken)
            => _bankReceiptBankReceiptDiscrepancyrepository.GetAttachment(importId, lineNumber, userId, cancellationToken);

        private static string ValidateDiscrepancyDescription(int lineNumber, string? value)
        {
            if (lineNumber < 2)
                throw new BaseException("شماره سطر وصولی معتبر نیست.");
            string? description = value?.Trim();
            if (string.IsNullOrEmpty(description) || description.Length > 2000)
                throw new BaseException("شرح الزامی است و باید حداکثر ۲۰۰۰ کاراکتر باشد.");
            return description;
        }

        public async Task<IReadOnlyCollection<BankReceiptBankDto>> BankReceiptBankGetAllAsync(CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var banks = await _banks.Get();
            return banks.OrderBy(b => b.BankName).ThenBy(b => b.Id).Select(b => new BankReceiptBankDto(b.Id, b.BankName, b.CentralBankCode, b._3Char)).ToArray();
        }
    }
}
