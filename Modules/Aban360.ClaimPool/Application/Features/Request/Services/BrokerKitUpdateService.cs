using Aban360.ClaimPool.Domain.Features.Request.Dto.Queries;
using Aban360.ClaimPool.Persistence.Features.Request.Commands.Implementations;
using Aban360.ClaimPool.Persistence.Features.Request.Queries.Contracts;
using Aban360.Common.ApplicationUser;
using Aban360.Common.Db.Constants.Literals;
using Aban360.Common.Db.Dapper;
using Aban360.Common.Db.Services;
using Aban360.Common.Exceptions;
using Microsoft.AspNetCore.Http;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.Configuration;

namespace Aban360.ClaimPool.Application.Features.Request.Services
{
    public interface IBrokerKitUpdateService
    {
        Task UpdateAsync(Guid trackId, int kitId, IAppUser appUser, CancellationToken cancellationToken);
    }

    internal sealed class BrokerKitUpdateService(
        ITrackingQueryService trackingQueryService,
        ICommonZoneService commonZoneService,
        IHttpContextAccessor contextAccessor,
        IConfiguration configuration) : AbstractBaseConnection(configuration), IBrokerKitUpdateService
    {
        public async Task UpdateAsync(Guid trackId, int kitId, IAppUser appUser, CancellationToken cancellationToken)
        {
            if (kitId <= 0 || !RequestDisplayService.GetKitCodeDictionary().Any(kit => kit.Id == kitId))
            {
                throw new InvalidTrackingException("یک کد کیت معتبر انتخاب کنید.");
            }

            TrackingOutputDto tracking = await trackingQueryService.Get(trackId);
            await commonZoneService.IsUserInZone(appUser, tracking.ZoneId);

            await using SqlConnection connection = _sqlReportConnection;
            await connection.OpenAsync(cancellationToken);
            await using SqlTransaction transaction = (SqlTransaction)await connection.BeginTransactionAsync(cancellationToken);
            MoshtrakCommandService command = new(connection, transaction);
            await command.UpdateBrokerKitAsync(GetDbName(tracking.ZoneId), tracking.ZoneId, tracking.TrackNumber, kitId, cancellationToken);

            OpLogWithTransactionCommandService opLog = new(contextAccessor, connection, transaction);
            string logText = string.Format(OpLogLiterals.RequestBrokerKitUpdate, tracking.TrackNumber, tracking.ZoneId, kitId);
            await opLog.Insert(logText, appUser);

            await transaction.CommitAsync(cancellationToken);
        }
    }
}
