using Aban360.Api.Cronjobs;
using Hangfire;

namespace Aban360.Api.Extensions
{
    internal static class ConfigureCronjobs
    {
        const int _fillMeterLifeHour = 4;
        const int _removeOldReportHour = 2;
        const int _removeOldReportMin = 45;
        const int _collectBillsHour = 17;
        internal static void AddCronjobs(this IConfiguration configuration)
        {
            FillMeterLife();
        }
        private static void RemoveOldReports(IConfiguration configuration)
        {
            int tresholdDay = int.Parse(configuration["FileManagement:ExcelExpireDay"]);
            string excelFilePath = configuration["FileManagement:ExcelPath"].ToString();
            string searchPattern = "*.xlsx";//todo: get from config         

            RecurringJob.AddOrUpdate(
                "RemoveOldReports",
                () => FileRemover.DeleteOldFiles(tresholdDay, excelFilePath, searchPattern),
                Cron.Daily(_removeOldReportHour, _removeOldReportMin));
        }

        private static void FillMeterLife()
        {
            RecurringJob.AddOrUpdate<MeterLifeJob>(
                $"_{nameof(MeterLifeJob)}",
                job => job.RunAsync(),
                Cron.Daily(_fillMeterLifeHour),
                GetOptions());
        }
        internal static void AddCollectBillsCronjob(this IConfiguration configuration)
        {
            if (!configuration.GetValue<bool>("CollectBills:RegisterDailyJob"))
                return;

            RecurringJob.AddOrUpdate<CollectBillsJob>(
                $"_{nameof(CollectBillsJob)}",
                job => job.RunAsync(),
                Cron.Daily(_collectBillsHour),
                GetOptions());
        }
        private static RecurringJobOptions GetOptions()
        {
            var options = new RecurringJobOptions
            {
                TimeZone = TimeZoneInfo.Local
            };
            return options;
        }
    }
}
