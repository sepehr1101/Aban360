using Aban360.ClaimPool.Domain.Constants;
using Aban360.ClaimPool.Domain.Features.Request.Dto.Queries;
using Aban360.ClaimPool.Persistence.Features.Request.Queries.Contracts;
using Aban360.Common.BaseEntities;
using Aban360.Common.Db.Dapper;
using Aban360.Common.Exceptions;
using Aban360.Common.Literals;
using Dapper;
using Microsoft.Extensions.Configuration;

namespace Aban360.ClaimPool.Persistence.Features.Request.Queries.Implementations
{
    internal sealed class MoshtrakQueryService : AbstractBaseConnection, IMoshtrakQueryService
    {
        public MoshtrakQueryService(IConfiguration configuration)
            : base(configuration)
        {
        }

        public async Task CheckOpenRequest(string nationalCode, int zoneId)
        {
            string dbName = GetDbName(zoneId);
            string query = GetHasOpenRequestByNationalCodeQuery(dbName);
            string? trackNumber = await _sqlReportConnection.QueryFirstOrDefaultAsync<string>(query, new { nationalCode });
            if (!string.IsNullOrWhiteSpace(trackNumber))
            {
                throw new InvalidTrackingException(ExceptionLiterals.InvalidOpenRequest(trackNumber));
            }
        }
        public async Task CheckOpenRequest(int customerNumber, int zoneId)
        {
            string dbName = GetDbName(zoneId);
            string query = GetHasOpenRequestByCustomerNumberCodeQuery(dbName);
            string? trackNumber = await _sqlReportConnection.QueryFirstOrDefaultAsync<string>(query, new { customerNumber, zoneId });
            if (!string.IsNullOrWhiteSpace(trackNumber))
            {
                throw new InvalidTrackingException(ExceptionLiterals.InvalidOpenRequest(trackNumber));
            }
        }
        public async Task<IEnumerable<MoshtrakOutputDto>> Get(MoshtrakGetDto inputDto, MoshtrakSearchTypeEnum searchType, bool hasException = true)
        {
            string dbName = GetDbName(inputDto.ZoneId);
            string query = GetInfoByConditionQuery(dbName, GetCondition(searchType));
            IEnumerable<MoshtrakOutputDto> result = await _sqlReportConnection.QueryAsync<MoshtrakOutputDto>(query, inputDto);
            if (hasException && !result.Any())
            {
                throw new InvalidTrackingException(ExceptionLiterals.InvalidTrackNumber);
            }
            return result;
        }
        public async Task<IEnumerable<MoshtrakOutputDto>> GetValid(MoshtrakGetDto inputDto, MoshtrakSearchTypeEnum searchType, bool hasException = true)
        {
            string dbName = GetDbName(inputDto.ZoneId);
            string query = GetValidInfoByConditionQuery(dbName, GetCondition(searchType));
            IEnumerable<MoshtrakOutputDto> result = await _sqlReportConnection.QueryAsync<MoshtrakOutputDto>(query, inputDto);
            if (hasException && !result.Any())
            {
                throw new InvalidTrackingException(ExceptionLiterals.InvalidTrackNumber);
            }
            return result;
        }
        public async Task<IEnumerable<PreviousRequestGetDto>> GetAllRequestByCustomerNumber(ZoneIdAndCustomerNumber inputDto)
        {
            string dbName = GetDbName(inputDto.ZoneId);
            string query = GetAllRequestByCustomerNumber(dbName);
            IEnumerable<PreviousRequestGetDto> result = await _sqlReportConnection.QueryAsync<PreviousRequestGetDto>(query, inputDto);
            if (!result.Any())
            {
                throw new InvalidTrackingException(ExceptionLiterals.NotFoundTrackingByBillId);
            }
            return result;
        }
        public async Task<MoshtrakOutputDto?> GetPreviousFinalizedCalculationAsync(int zoneId, int customerNumber, int trackNumber)
        {
            string dbName = GetDbName(zoneId);
            // Do not read the open request or an arbitrary moshtrak row for the customer.
            string query = $"""
                SELECT TOP (1) master_sif MainSiphon,
                    N_Ted_Mas SewageDomesticUnit, N_Ted_Tej SewageCommercialUnit,
                    N_Ted_Vhd SewageOtherUnit, N_Fix SewageContractualCapacity,
                    cod_takh DiscountTypeId, ted_takh DiscountCount, s34, s35
                FROM [{dbName}].dbo.moshtrak
                WHERE town = @ZoneId AND radif = @CustomerNumber
                    AND sabt = 1 AND ISNULL(TrackingNumber, 0) <> @TrackNumber
                ORDER BY date_sabt DESC, Id DESC
                """;
            return await _sqlReportConnection.QueryFirstOrDefaultAsync<MoshtrakOutputDto>(query,
                new { zoneId, customerNumber, trackNumber });
        }

        public async Task<MoshtrakOutputDto> Get(int id, int zoneId)
        {
            string dbName = GetDbName(zoneId);
            string query = GetInfoByIdQuery(dbName);
            MoshtrakOutputDto? result = await _sqlReportConnection.QueryFirstOrDefaultAsync<MoshtrakOutputDto>(query, new { id });
            if (result is null)
            {
                throw new InvalidTrackingException(ExceptionLiterals.InvalidTrackNumber);
            }
            return result;
        }
        public async Task<RequestBasicInfoGetDto> GetBasicInfo(int trackNumber, int zoneId)
        {
            string dbName = GetDbName(zoneId);
            string query = GetBasicInfoByTrackNumberQuery(dbName);
            RequestBasicInfoGetDto? result = await _sqlReportConnection.QueryFirstOrDefaultAsync<RequestBasicInfoGetDto>(query, new { trackNumber });
            if (result is null)
            {
                throw new InvalidTrackingException(ExceptionLiterals.InvalidTrackNumber);
            }
            return result;
        }

        private string GetBaseQuery(string dbName)
        {
            return $@"Select
                        m.Id,
						t46.C0 RegionId,
						t46.C2 RegionTitle,
                    	m.town ZoneId,
                    	t51.C2 ZoneTitle,
                    	m.radif CustomerNumber,
                        TRIM(m.eshtrak) ReadingNumber,
                    	TRIM(m.name) FirstName,
                    	TRIM(m.family) Surname,
                        TRIM(m.name) + ' ' + TRIM(m.family) FullName,
                     	TRIM(m.father_nam) FatherName,
                    	TRIM(m.meli_cod) NationalCode,
                    	TRIM(m.phone_no) PhoneNumber,
                    	TRIM(m.mobile) MobileNumber,
                    	m.date_ask RequestDateJalali,
                    	TRIM(m.address) Address,
                    	TRIM(m.post_cod)PostalCode,
                    	TRIM(m.NeighbourBillID) NeighbourBillId,
                    	m.TrackingNumber TrackNumber,
                        m.par_no	StringTrackNumber,
                        m.cod_enshab UsageId,
						t41.C1 UsageTitle,	
                        m.Sabt IsRegistered,
						m.arse Premises,
						m.aian ImprovementOverall,
						m.aian_mas ImprovementDomestic,
						m.aian_tej ImprovementCommercial,
						m.tedad_vahd OtherUnit,
						m.tedad_mas DomesticUnit,
						m.tedad_tej CommercialUnit,
						m.fix_mas ContractualCapacity,
						m.N_Ted_Vhd SewageOtherUnit,
						m.N_Ted_Mas SewageDomesticUnit,
						m.N_Ted_Tej SewageCommercialUnit,
						m.N_Fix SewageContractualCapacity,
						m.sif_1 Siphon100,
						m.sif_2 Siphon125,
						m.sif_3 Siphon150,
						m.sif_4 Siphon200,
						IIF(m.master_sif=0,IIF(m.sif_1=0,IIF(m.sif_2=0,m.sif_3,m.sif_2),m.sif_1),m.master_sif) MainSiphon,
						m.sif_mosh_1 CommonSiphon,
						m.enshab MeterDiameterId ,
						t5.C2 MeterDiameterTitle ,
						m.cod_takh DiscountTypeId,
						t15.C1 DiscountTypeTitle,
						m.ted_takh DiscountCount,
						m.ted_afrad FamilyCount,
						m.ted_khane HouseholdNumber,
						m.edareh_k IsSpecial,
						m.CounterType,
                        ct.Title CounterTypeTitle,
						m.zarib_f RegionMultiplier,

						TRIM(m.C99) NotificationMobile,
						TRIM(m.sharh) Description ,
                        m.zarib_f HouseValue,
                    	m.noe_va BranchTypeId,
                    	t7.c1 BranchTypeTitle,
                        m.mojavz IsNonPermanent,
                        TRIM(m.BLOCK_COD) BlockId,
                        m.Kit_Code KitId,
                        m.Kargozari BrokerId,
						m.sh_no CertificateNumber,
                        m.s0,
                        m.s1,
                        m.s2,
                        m.s3,
                        m.s4,
                        m.s5,
                        m.s8,
                        m.s9,
                        m.s10,
                        m.s11,
                        m.s12,
                        m.s13,
                        m.s14,
                        m.s15,
                        m.s16,
                        m.s17,
                        m.s18,
                        m.s19,
                        m.s20,
                        m.s21,
                        m.s22,
                        m.s23,
                        m.s24,
                        m.s25,
                        m.s26,
                        m.s27,
                        m.s28,
                        m.s29,
                        m.s30,
                        m.s31,
                        m.s32,
                        m.s33,
                        m.s34,
                        m.s35,
                        m.s36,
                        m.s37,
                        m.s38,
                        m.s39,
                        m.s40,
                        m.s41,
                        m.s42,
                        m.s43,
                        m.s44,
                        m.s45,
                        m.s46,
                        m.s47,
                        m.s48
                    From [{dbName}].dbo.moshtrak m
                    Left Join Db70.dbo.T51 t51
                    	ON m.town=t51.C0
					Left Join Db70.dbo.t46 t46
						ON t51.C1=t46.C0
					Left Join Db70.dbo.T5 t5
						ON m.enshab=t5.C0
					Left Join Db70.dbo.T41 t41
						ON m.cod_enshab=t41.C0
					Left Join Db70.dbo.T15 t15
						ON m.cod_takh=t15.C0
                    Left join [Db70].dbo.T7 t7
                    	On m.noe_va=t7.C0
					Join [Db70].dbo.CounterType ct
						ON m.CounterType=ct.Id";
        }
        private string GetCondition(MoshtrakSearchTypeEnum searchType)
        {
            return searchType switch
            {
                MoshtrakSearchTypeEnum.ByTrackNumber => " trackingnumber=@TrackNumber ",
                MoshtrakSearchTypeEnum.ByCustomerNumber => " radif=@customerNumber AND town=@zoneId ",
                MoshtrakSearchTypeEnum.ByNationalCode => " TRIM(meli_cod)=@nationalCode ",
                _ => string.Empty,
            };
        }
        private string GetHasOpenRequestByNationalCodeQuery(string dbName)
        {
            return $@"Select TrackingNumber
                    From [{dbName}].dbo.Moshtrak 
                    Where 
                    	TRIM(meli_cod)=@NationalCode AND
                    	sabt=0";
        }
        private string GetHasOpenRequestByCustomerNumberCodeQuery(string dbName)
        {
            return $@"Select TrackingNumber
                    From [{dbName}].dbo.Moshtrak 
                    Where 
                    	radif=@customerNumber AND
						town=@zoneId AND
                    	sabt=0";
        }
        private string GetInfoByConditionQuery(string dbName, string condition)
        {
            return $@"{GetBaseQuery(dbName)}
                    where {condition}
                    Order By m.date_ask Desc";
        }
        private string GetValidInfoByConditionQuery(string dbName, string condition)
        {
            return $@"{GetBaseQuery(dbName)}
                    where {condition} AND sabt<>1
                    Order By m.date_ask Desc";
        }
        private string GetInfoByIdQuery(string dbName)
        {
            return $@"{GetBaseQuery(dbName)}
                    Where m.id=@id";
        }
        private string GetAllRequestByCustomerNumber(string dbName)
        {
            return $@";With Cte As(
                        	Select 
                            	m.radif CustomerNumber,
                            	m.town ZoneId,
                            	t51.C2 ZoneTitle,
                            	t46.C0 RegionId,
                            	t46.C2 RegionTitle,
                            	m.Cod_enshab UsageId,
                            	t41.C1 UsageTitle,
                            	m.TrackingNumber TrackNumber,
                            	m.par_no StringTrackNumber,
                            	m.date_ask RequestDateJalali,
                            	m.date_sabt RegisterDateJalali,
                            	m.s0,
                            	m.s1,
                            	m.s2,
                            	m.s3,
                            	m.s4,
                            	m.s5,
                            	m.s8,
                            	m.s9,
                            	m.s10,
                            	m.s11,
                            	m.s12,
                            	m.s13,
                            	m.s14,
                            	m.s15,
                            	m.s16,
                            	m.s17,
                            	m.s18,
                            	m.s19,
                            	m.s20,
                            	m.s21,
                            	m.s22,
                            	m.s23,
                            	m.s24,
                            	m.s25,
                            	m.s26,
                            	m.s27,
                            	m.s28,
                            	m.s29,
                            	m.s30,
                            	m.s31,
                            	m.s32,
                            	m.s33,
                            	m.s34,
                            	m.s35,
                            	m.s36,
                            	m.s37,
                            	m.s38,
                            	m.s39,
                            	m.s40,
                            	m.s41,
                            	m.s42,
                            	m.s43,
                            	m.s44,
                            	m.s45,
                            	m.s46,
                            	m.s47,
                            	m.s48
                            From [{dbName}].dbo.moshtrak m
                            Join [Db70].dbo.T51 t51 
                            	ON m.town=t51.C0
                            Join [Db70].dbo.T46 t46 
                            	ON t51.C1=t46.C0
                            Join [Db70].dbo.T41 t41 
                            	ON m.cod_enshab=t41.C0
                            Where m.radif=@CustomerNumber
                        )
                        Select 
                        	c.*,
                        	t.ServiceGroup_FK ServiceGroupId
                        From Cte c
                        Left Join AbAndFazelab.dbo.Tracking t
                        	ON c.TrackNumber=t.TrackNumber
                        Where t.Status=0
                        Order By c.RequestDateJalali";
        }
        private string GetBasicInfoByTrackNumberQuery(string dbName)
        {
            return $@"Select Top 1
                        t46.C0 RegionId,
                        t46.C2 RegionTitle,
                    	m.town ZoneId,
                    	t51.C2 ZoneTitle,
                    	TRIM(m.name) FirstName,
                    	TRIM(m.family) Surname,
                    	TRIM(m.name) + ' ' +TRIM(m.family) FullName,
                    	TRIM(m.father_nam) FatherName,
                    	m.noe_va BranchTypeId,
                    	t7.C1 BranchTypeTitle,
                    	m.radif CustomerNumber,
                    	m.eshtrak ReadingNumber,
                    	m.TrackingNumber TrackNumber,
                    	TRIM(m.address) Address,
                    	TRIM(m.post_cod) PostalCode,
                    	TRIM(m.meli_cod) NationalCode,
                    	TRIM(m.sharh) Description,
                    	m.date_ask RequestDateJalali,
                    	m.date_sabt RegisterDateJalali,
                    	m.ted_takh DiscountCount,
                    	m.cod_takh DiscountTypeId,
                    	t15.C1 DiscountTypeTitle,
                    	m.phone_no PhoneNumber,
                    	m.NeighbourBillID,
                    	t.ServiceGroup_FK ServiceGroupId,
                    	t10.C1 ServiceGroupTitle,
                    	t.Status PreviousStatusId,
                    	s.SummaryDescription PreviousStatusTitle,
                    	t.DateTimeJalali PreviousStepDateJalali,
                    	t.BillID ,
                    	t.TrackID PreviousTrackId,
                        m.s0,
                        m.s1,
                        m.s2,
                        m.s3,
                        m.s4,
                        m.s5,
                        m.s8,
                        m.s9,
                        m.s10,
                        m.s11,
                        m.s12,
                        m.s13,
                        m.s14,
                        m.s15,
                        m.s16,
                        m.s17,
                        m.s18,
                        m.s19,
                        m.s20,
                        m.s21,
                        m.s22,
                        m.s23,
                        m.s24,
                        m.s25,
                        m.s26,
                        m.s27,
                        m.s28,
                        m.s29,
                        m.s30,
                        m.s31,
                        m.s32,
                        m.s33,
                        m.s34,
                        m.s35,
                        m.s36,
                        m.s37,
                        m.s38,
                        m.s39,
                        m.s40,
                        m.s41,
                        m.s42,
                        m.s43,
                        m.s44,
                        m.s45,
                        m.s46,
                        m.s47,
                        m.s48
                    From [{dbName}].dbo.moshtrak m
                    Join [AbAndFazelab].dbo.Tracking t
                    	ON m.TrackingNumber=t.TrackNumber
                    Join [AbAndFazelab].dbo.Status s
                    	ON t.status=s.StatusID
                    Join [Db70].dbo.T51 t51 
                        	ON m.town=t51.C0
                     Join [Db70].dbo.T46 t46 
                        	ON t51.C1=t46.C0
                     Join [Db70].dbo.T41 t41_1 
                        	ON m.cod_enshab=t41_1.C0
                     Join [Db70].dbo.T7 t7
                        	ON m.noe_va=t7.C0
                     Join [Db70].dbo.T15 t15
                        	ON m.cod_takh=t15.C0
                     Join [Db70].dbo.T10 t10
                        	ON t.ServiceGroup_FK=t10.C0
                    Where m.trackingNumber=@TrackNumber
                    Order by t.DateAndTime Desc";
        }
    }
}
