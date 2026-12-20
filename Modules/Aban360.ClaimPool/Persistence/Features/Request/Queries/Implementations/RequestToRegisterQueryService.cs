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
							ZoneId,
					        TrackNumber,
					        DateAndTime,
					        DateTimeJalali,
					        Status,
					        Rn = ROW_NUMBER() OVER (PARTITION BY trackNumber ORDER BY DateAndTime DESC)
					    FROM AbAndFazelab.dbo.Tracking
					    WHERE ZoneId = @ZoneId
					),
					MoshtrakInfo AS
					(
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
							m.Sabt
						FROM [{dbName}].dbo.moshtrak m
						Join AmountConfirmTracking a
							ON m.Town = a.ZoneId AND m.TrackingNumber = a.TrackNumber AND a.Status = 75 AND a.Rn = 1
						Left Join Db70.dbo.T51 t51
						    ON m.town=t51.C0
						Left Join Db70.dbo.t46 t46
							ON t51.C1=t46.C0
						Where m.Town = @ZoneId
					),
					VosolSum AS
					(
					    SELECT
					        v.Town,
					        v.Radif,
					        SUM(v.Pard) AS PardVosol,
							MAX(v.date_sabt) PardRegisterDateJalali
							FROM [{dbName}].dbo.VosolEn v
							Where Exists 
							(
								SELECT 1
								FROM [{dbName}].dbo.Moshtrak m
								WHERE
									m.Town = @ZoneId AND
								    m.Town = v.Town AND  
								    m.Radif = v.Radif AND
								    m.Sabt = 0 AND
								    EXISTS
								    (
								        SELECT 1
								        FROM [{dbName}].dbo.Ghest g
								        WHERE 
											g.Town = @ZoneId AND
								            g.Town = v.Town AND
								            g.Radif_G = v.Radif AND
								            g.Par_No= m.Par_No AND
								            g.No_Gest = 0 AND
								            TRY_CONVERT(BIGINT, g.Sh_Pard1) = TRY_CONVERT(BIGINT, v.Sh_Pard)
					                )
							 )
							GROUP BY v.Town, v.Radif
					),
					KartSum AS
					(
						SELECT
							Town,
							Radif,
							SUM(Pard) AS PardKart,
							MAX(barge) KartBarge
						FROM [{dbName}].dbo.Kart
						Where Town = @ZoneId
						GROUP BY Town, Radif
						Having SUM(Pard)>0
					)
					SELECT
						m.RegionId,
						m.RegionTitle,
						m.ZoneId,
						m.ZoneTitle,
						m.CustomerNumber,
						m.TrackingNumber,
						m.TrackNumber,
						m.FirstName,
						m.Surname,
						m.FullName,
						m.NationalCode,
						m.PhoneNumber,
						m.MobileNumber,
						m.RequestDateJalali,
						m.Address,
						m.PostalCode,
						m.NeighbourBillId,
						m.NotificationNumber,
						m.AmountRegisteredDateTime,
						m.AmountRegisteredDateJalali,
						ISNULL(k.PardKart, 0) AS PardKart,
						ISNULL(vs.PardVosol, 0) AS PardVosol
					FROM moshtrakInfo m
					Left Join VosolSum vs
						ON m.ZoneId = vs.Town AND m.CustomerNumber = vs.Radif
					Left Join KartSum k
						ON m.ZoneId = k.Town AND m.CustomerNumber = k.Radif AND k.PardKart > 0
					WHERE
						m.Sabt = 0 AND
						m.AmountRegisteredDateJalali > '1400/01/01' AND
						--k.serial = 0 AND
						ISNULL(vs.PardVosol, 0) >= ISNULL(k.PardKart, 0);";
        }
    }
}
