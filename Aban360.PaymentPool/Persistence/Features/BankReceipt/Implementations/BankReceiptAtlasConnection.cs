using Microsoft.Data.SqlClient;
using Microsoft.Extensions.Configuration;

namespace Aban360.PaymentPool.Persistence.Features.BankReceipt.Implementations
{
    internal abstract class BankReceiptAtlasConnection(IConfiguration configuration)
    {
        protected SqlConnection CreateAtlasConnection()
        {
            string? configuredConnection = configuration.GetConnectionString("PaymentPoolConnection");
            string? connectionString = string.IsNullOrWhiteSpace(configuredConnection)
                ? configuration.GetConnectionString("ReportConnection")
                : configuredConnection;

            if (string.IsNullOrWhiteSpace(connectionString))
                throw new InvalidOperationException("Configure PaymentPoolConnection or ReportConnection for bank receipts.");

            SqlConnectionStringBuilder connection = new(connectionString);
            if (!string.IsNullOrWhiteSpace(configuredConnection) &&
                !string.Equals(connection.InitialCatalog, "Atlas", StringComparison.OrdinalIgnoreCase))
                throw new InvalidOperationException("PaymentPoolConnection must target Atlas.");

            connection.InitialCatalog = "Atlas";
            return new SqlConnection(connection.ConnectionString);
        }
    }
}
