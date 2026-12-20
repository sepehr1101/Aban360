using Aban360.ClaimPool.Domain.Features.Request.Dto.Queries;
using Aban360.Common.Db.Dapper;
using Dapper;
using Microsoft.Extensions.Configuration;

namespace Aban360.ClaimPool.Persistence.Features.Request.Queries.Implementations
{
    public interface IRequestToRegisterQueryService
    {

        Task<IEnumerable<RequestToRegisterGetDto>> Get(int zoneId);

    }

    internal sealed class RequestToRegisterQueryService : AbstractBaseConnection, IRequestToRegisterQueryService
    {
        public RequestToRegisterQueryService(IConfiguration configuration)
            : base(configuration)
        {
        }

        public async Task<IEnumerable<RequestToRegisterGetDto>> Get(int zoneId)
        {
            string dbName = GetDbName(zoneId);
            string query = GetQuery(dbName);
            IEnumerable<RequestToRegisterGetDto> result = await _sqlReportConnection.QueryAsync<RequestToRegisterGetDto>(query, new { zoneId });
            return result;
        }

        private string GetQuery(string dbName)
        {
            return $@";With AmountConfirmTracking AS
					(
					    SELECT
					        *,
					        Rn = ROW_NUMBER() OVER (PARTITION BY trackNumber ORDER BY DateAndTime DESC)
					    FROM AbAndFazelab.dbo.Tracking
					    WHERE ZoneId = @ZoneId
					),
					VosolSum AS
					(
					    SELECT
					        Town,
					        Radif,
					        SUM(Pard) AS PardVosol,
							MAX(date_sabt) PardRegisterDateJalali
						FROM [{dbName}].dbo.VosolEn
						WHERE Town = @ZoneId 
						GROUP BY Town, Radif
					),
					KartSum AS
					(
						SELECT
							Town,
							Radif,
							SUM(Pard) AS PardKart,
							MAX(barge) KartBarge
						FROM [{dbName}].dbo.Kart
						WHERE Town = @ZoneId 
						GROUP BY Town, Radif
					)
					SELECT
						t46.C0 RegionId,
						t46.C2 RegionTitle,
						m.town ZoneId,
						t51.C2 ZoneTitle,
						m.Radif CustomerNumber,
						m.TrackingNumber,
						a.TrackNumber,
						TRIM(m.name) FirstName,
						TRIM(m.family) Surname,
						TRIM(m.name) + ' ' + TRIM(m.family) FullName,
						TRIM(m.meli_cod) NationalCode,
						TRIM(m.phone_no) PhoneNumber,
						TRIM(m.mobile) MobileNumber,
						m.date_ask RequestDateJalali,
						TRIM(m.address) Address,
						TRIM(m.post_cod)PostalCode,
						TRIM(m.NeighbourBillID) NeighbourBillId,
						m.C99 NotificationNumber,
						a.DateAndTime AmountRegisteredDateTime,
						a.DateTimeJalali AmountRegisteredDateJalali,
						ISNULL(k.PardKart, 0) AS PardKart,
						ISNULL(vs.PardVosol, 0) AS PardVosol
					FROM [{dbName}].dbo.moshtrak m
					Join AmountConfirmTracking a
						ON m.Town = a.ZoneId AND m.TrackingNumber = a.TrackNumber AND a.Status = 75 AND a.Rn = 1
					Left Join VosolSum vs
						ON m.Town = vs.Town AND m.Radif = vs.Radif
					Left Join KartSum k
						ON m.Town = k.Town AND m.Radif = k.Radif
					Left Join Db70.dbo.T51 t51
					    ON m.town=t51.C0
					Left Join Db70.dbo.t46 t46
						ON t51.C1=t46.C0
					WHERE
						m.Town = @ZoneId AND
						m.Sabt = 0 AND
						a.DateTimeJalali > '1400/01/01' AND
						--k.serial = 0 AND
						ISNULL(vs.PardVosol, 0) > ISNULL(k.PardKart, 0);";
        }
    }
}
