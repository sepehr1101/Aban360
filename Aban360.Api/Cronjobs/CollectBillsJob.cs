using Aban360.CalculationPool.Application.Features.CollectBills.Services;
using Aban360.Common.Extensions;
using Hangfire;

namespace Aban360.Api.Cronjobs
{
    [DisableConcurrentExecution(timeoutInSeconds: 3600)]
    public class CollectBillsJob
    {
        private readonly ICollectBillsApplicationService _collectBillsService;
        private readonly IWebHostEnvironment _webHostEnvironment;
        private readonly ILogger<CollectBillsJob> _logger;
        private const int CancelAfterMinutes = 10;
        public CollectBillsJob(
            ICollectBillsApplicationService collectBillsService,
            IWebHostEnvironment webHostEnvironment,
            ILogger<CollectBillsJob> logger)
        {
            _collectBillsService = collectBillsService;
            _collectBillsService.NotNull(nameof(collectBillsService));

            _webHostEnvironment = webHostEnvironment;
            _webHostEnvironment.NotNull(nameof(webHostEnvironment));

            _logger = logger;
            _logger.NotNull(nameof(logger));

        }

        [AutomaticRetry(Attempts = 0)]
        public async Task RunAsync()
        {
            if (!_webHostEnvironment.IsDevelopment())
            {
                DateTime billDate = DateTime.Today.AddDays(-1);
                _logger.LogInformation("Queueing CollectBills export for {BillDate:yyyy-MM-dd}.", billDate);
                using CancellationTokenSource cts = new(TimeSpan.FromMinutes(CancelAfterMinutes));
                await _collectBillsService.Initialize(billDate, cts.Token);
                _logger.LogInformation("CollectBills export queued for {BillDate:yyyy-MM-dd}; delivery is not yet complete.", billDate);
            }
        }
    }
}
