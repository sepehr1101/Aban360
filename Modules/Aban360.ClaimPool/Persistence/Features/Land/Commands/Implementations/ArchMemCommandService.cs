using Aban360.ClaimPool.Domain.Features.Land.Dto.Commands;
using Aban360.ClaimPool.Persistence.Constants.Literals;
using Aban360.Common.Exceptions;
using Aban360.Common.Extensions;
using Aban360.ReportPool.Domain.Base;
using Dapper;
using System.Data;

namespace Aban360.ClaimPool.Persistence.Features.Land.Commands.Implementations
{
    public sealed class ArchMemCommandService
    {
        private readonly IDbConnection _sqlConnection;
        private readonly IDbTransaction _dbTransaction;

        public ArchMemCommandService(IDbConnection sqlConnection, IDbTransaction transaction)
        {
            _sqlConnection = sqlConnection;
            _sqlConnection.NotNull(nameof(sqlConnection));

            _dbTransaction = transaction;
            _dbTransaction.NotNull(nameof(_dbTransaction));
        }

        public async Task<int> InsertNew(CustomerInsertDto insertDto, string dbName)
        {
            string command = GetInsertQuery(dbName);
            int? insertResultId = await _sqlConnection.QueryFirstOrDefaultAsync<int>(command, insertDto, _dbTransaction);
            if (insertResultId is null || insertResultId <= 0)
            {
                throw new InvalidCustomerCommandException(ExceptionLiterals.InvalidInsertArchmem);
            }

            return insertResultId.Value;
        }
        public async Task<int> Insert(CustomerUpdateDto updateDto, string fromDbName, string insertToDbName, bool preserveInstallationDates = false)
        {
            string command = GetInsertByPreviousRecordQuery(fromDbName, insertToDbName, preserveInstallationDates);
            int? insertResultId = await _sqlConnection.QueryFirstOrDefaultAsync<int>(command, updateDto, _dbTransaction);
            if (insertResultId is null || insertResultId <= 0)
            {
                throw new InvalidCustomerCommandException(ExceptionLiterals.InvalidInsertArchmem);
            }

            return insertResultId.Value;
        }
        public async Task<int> Insert(CustomerTechnicalUpdateDto updateDto, string fromDbName, string insertToDbName)
        {
            string command = GetInsertByPreviousRecordAndUseCurrentTechnicalQuery(fromDbName, insertToDbName);
            int? insertResultId = await _sqlConnection.QueryFirstOrDefaultAsync<int>(command, updateDto, _dbTransaction);
            if (insertResultId is null || insertResultId <= 0)
            {
                throw new InvalidCustomerCommandException(ExceptionLiterals.InvalidInsertArchmem);
            }

            return insertResultId.Value;
        }
        public async Task<int> Insert(CustomerEstateUpdateDto updateDto, string fromDbName, string insertToDbName)
        {
            string command = GetInsertByPreviousRecordAndUseCurrentEstateQuery(fromDbName, insertToDbName);
            int? insertResultId = await _sqlConnection.QueryFirstOrDefaultAsync<int>(command, updateDto, _dbTransaction);
            if (insertResultId is null || insertResultId <= 0)
            {
                throw new InvalidCustomerCommandException(ExceptionLiterals.InvalidInsertArchmem);
            }

            return insertResultId.Value;
        }
        public async Task<int> Insert(CustomerBranchTypeUpdateDto updateDto, string fromDbName, string insertToDbName)
        {
            string command = GetInsertByPreviousRecordAndUseCurrentBranchTypeQuery(fromDbName, insertToDbName);
            int? insertResultId = await _sqlConnection.QueryFirstOrDefaultAsync<int>(command, updateDto, _dbTransaction);
            if (insertResultId is null || insertResultId <= 0)
            {
                throw new InvalidCustomerCommandException(ExceptionLiterals.InvalidInsertArchmem);
            }

            return insertResultId.Value;
        }
        public async Task<int> Insert(CustomerDeletionStateUpdateDto updateDto, string fromDbName, string insertToDbName)
        {
            string command = GetInsertByPreviousRecordAndUseCurrentDeletionStateQuery(fromDbName, insertToDbName);
            int? insertResultId = await _sqlConnection.QueryFirstOrDefaultAsync<int>(command, updateDto, _dbTransaction);
            if (insertResultId is null || insertResultId <= 0)
            {
                throw new InvalidCustomerCommandException(ExceptionLiterals.InvalidInsertArchmem);
            }

            return insertResultId.Value;
        }
        public async Task<int> Insert(CustomerMobileUpdateDto updateDto, string dbName)
        {
            string command = GetContactOrVillageQuery(dbName, changeVillage: false);
            int? insertResultId = await _sqlConnection.QueryFirstOrDefaultAsync<int>(command, updateDto, _dbTransaction);
            if (insertResultId is null || insertResultId <= 0)
            {
                throw new InvalidCustomerCommandException(ExceptionLiterals.InvalidInsertArchmem);
            }

            return insertResultId.Value;
        }
        public async Task<int> Insert(CustomerBranchTypeUpdateDto updateDto, string dbName)
        {
            string command = GetInsertBranchTypeQuery(dbName);
            int? insertResultId = await _sqlConnection.QueryFirstOrDefaultAsync<int>(command, updateDto, _dbTransaction);
            if (insertResultId is null || insertResultId <= 0)
            {
                throw new InvalidCustomerCommandException(ExceptionLiterals.InvalidInsertArchmem);
            }

            return insertResultId.Value;
        }
        public async Task<int> Insert(CustomerDeletionStateUpdateDto updateDto, string dbName)
        {
            string command = GetInsertDeletionStateQuery(dbName);
            int? insertResultId = await _sqlConnection.QueryFirstOrDefaultAsync<int>(command, updateDto, _dbTransaction);
            if (insertResultId is null || insertResultId <= 0)
            {
                throw new InvalidCustomerCommandException(ExceptionLiterals.InvalidInsertArchmem);
            }

            return insertResultId.Value;
        }
        public async Task<int> Insert(CustomerHouseholdUpdateDto updateDto, string dbName)
        {
            string command = GetInsertHouseholdQuery(dbName);
            int? insertResultId = await _sqlConnection.QueryFirstOrDefaultAsync<int>(command, updateDto, _dbTransaction);
            if (insertResultId is null || insertResultId <= 0)
            {
                throw new InvalidCustomerCommandException(ExceptionLiterals.InvalidInsertArchmem);
            }

            return insertResultId.Value;
        }
        public async Task<int> Insert(SubscriptionAssignmentUpdateDto updateDto, string dbName)
        {
            string command = GetInsertSubscriptionAssignmentQuery(dbName);
            int? insertResultId = await _sqlConnection.QueryFirstOrDefaultAsync<int>(command, updateDto, _dbTransaction);
            if (insertResultId is null || insertResultId <= 0)
            {
                throw new InvalidCustomerCommandException(ExceptionLiterals.InvalidInsertArchmem);
            }

            return insertResultId.Value;
        }
        public async Task<int> Insert(MeterInstallationUpdateDto updateDto, string dbName)
        {
            string command = GetInsertMeterInstallationDateQuery(dbName);
            int? insertResultId = await _sqlConnection.QueryFirstOrDefaultAsync<int>(command, updateDto, _dbTransaction);
            if (insertResultId is null || insertResultId <= 0)
            {
                throw new InvalidCustomerCommandException(ExceptionLiterals.InvalidInsertArchmem);
            }

            return insertResultId.Value;
        }
        public async Task<int> Insert(CustomerEmptyUnitUpdateDto updateDto, string dbName)
        {
            string command = GetInsertEmptyUnitQuery(dbName);
            int? insertResultId = await _sqlConnection.QueryFirstOrDefaultAsync<int>(command, updateDto, _dbTransaction);
            if (insertResultId is null || insertResultId <= 0)
            {
                throw new InvalidCustomerCommandException(ExceptionLiterals.InvalidInsertArchmem);
            }

            return insertResultId.Value;
        }

        private string GetInsertQuery(string dbName)
        {
            //todo: Mojavz , balansing
            return @$"INSERT INTO [{dbName}].dbo.arch_mem
                    (
                    	town, radif, par_no, eshtrak, name, family, father_nam, enshab, cod_enshab,
                    	tedad_vahd, tedad_mas, ted_khane, tedad_tej, date_sabt, arse, aian, aian_mas,
                    	aian_tej, ask_ab, inst_ab, ask_fas, inst_fas, address, pelak, bed_bes, edareh_k,
                    	hasf, n_ab, n_faz, noe_va, master_sif, sif_1, sif_2, sif_3, sif_4, sif_mosh_1,
                    	fix_mas, group1, serial_co, G_inst_ab, G_inst_fas, operator, date_roz, POST_COD,
                    	PHONE_NO, MOBILE, MELI_COD, oRadif, sif_5, sif_6, sif_7, sif_8, bill_id, MOJAVZ,
                    	c20, balansing, tmp_date_sabt, tmp_ask_ab, tmp_ask_fas, tmp_inst_ab,
                    	tmp_inst_fas, tmp_g_inst_ab, tmp_g_inst_fas, tmp_date_roz, Khali_s, Senf, date_KHANE--,x,y,DATEINS, 
                    )
                    VALUES
                    (    
                        @ZoneId, @CustomerNumber, ' ', @ReadingNumber, @FirstName, @SurName, @FatherName, @MeterDiamterId, @UsageSellId,
                        @OtherUnit, @DomesticUnit, @HouseholdNumber, @CommertialUnit, @ToDayDateJalali, @Premises, @ImprovementOverall, @ImprovementDomestic,
                        @ImprovementCommertial, @MeterRequestDateJalali, @MeterInstallationDateJalali, @SewageRequestDateJalali, @SewageInstallationDateJalali, @Address, @Plaque, @WaterDebt, @IsSpecial,
                        @DeletionStateId, @NAb, @NFaz, @BranchTypeId, @MainSiphon, @Siphon100, @Siphon125, @Siphon150, @Siphon200, @CommonSiphon,
                        @ContractualCapacity, @UsageConsumptionId, @BodySerial, @MeterRegisterDateJalali, @SewageRegisterDateJalali,  {ReportLiterals.RayabOperator}, @ToDayDateJalali, @PostalCode,
                        @PhoneNumber, @MobileNumber, @NationalCode, @CustomerNumber, @Siphon5, @Siphon6, @Siphon7, @Siphon8, @BillId, 0,
                        @C20, 0, '', '', '',     '',
                        '', '', '', '', @EmptyUnit, @GuildId, @HouseholdDateJalali--,@x,@y,@ToDayDateJalaliWithFragmentYear
                   )

                    SELECT CAST(SCOPE_IDENTITY() AS INT)";
        }
        private string GetInsertByPreviousRecordQuery(string fromDbName, string insertToDbName, bool preserveInstallationDates)
        {
            string waterPhysical = preserveInstallationDates ? "installation.WaterPhysical" : "@MeterInstallationDateJalali";
            string sewagePhysical = preserveInstallationDates ? "installation.SewagePhysical" : "@SewageInstallationDateJalali";
            string waterRegistration = preserveInstallationDates ? "installation.WaterRegistration" : "@MeterRegisterDateJalali";
            string sewageRegistration = preserveInstallationDates ? "installation.SewageRegistration" : "@SewageRegisterDateJalali";
            string installationSource = preserveInstallationDates ? GetCurrentInstallationDatesSource(fromDbName) : string.Empty;
            return @$";With cte as
                    (
                    	Select Top 1 *
                    	From [{fromDbName}].dbo.arch_mem 
                    	Where 
                    		town=@zoneId AND
                    		radif=@customerNumber 
                    	Order By date_roz desc,id desc
                    )
                    INSERT INTO [{insertToDbName}].dbo.arch_mem(
                    	town, radif, par_no, eshtrak, name, family, father_nam, enshab, cod_enshab,
                    	tedad_vahd, tedad_mas, ted_khane, tedad_tej, date_sabt, arse, aian, aian_mas,
                    	aian_tej, ask_ab, inst_ab, ask_fas, inst_fas, address, pelak, bed_bes, edareh_k,
                    	hasf, n_ab, n_faz, noe_va, master_sif, sif_1, sif_2, sif_3, sif_4, sif_mosh_1,
                    	fix_mas, group1, serial_co, G_inst_ab, G_inst_fas, operator, date_roz, POST_COD,
                        PHONE_NO, MOBILE, MELI_COD, oRadif, sif_5, sif_6, sif_7, sif_8, bill_id, VillageId, MOJAVZ,
                    	c20, balansing, tmp_date_sabt, tmp_ask_ab, tmp_ask_fas, tmp_inst_ab,
                    	tmp_inst_fas, tmp_g_inst_ab, tmp_g_inst_fas, tmp_date_roz, Khali_s, Senf, date_KHANE--,x,y,DATEINS, 
                    )
                    SELECT 
                         town, radif, ' ' AS par_no, @ReadingNumber, @FirstName, @SurName, @FatherName, @MeterDiameterId, @UsageSellId,
                        @OtherUnit, @DomesticUnit, @HouseholdNumber, @CommertialUnit, @ToDayDateJalali, @Premises, @ImprovementOverall, @ImprovementDomestic,
                        @ImprovementCommertial, @MeterRequestDateJalali, {waterPhysical}, @SewageRequestDateJalali, {sewagePhysical}, @Address, @Plaque, bed_bes, @IsSpecial,
                        @DeletionStateId, n_ab, n_faz, @BranchTypeId, @MainSiphon, @Siphon100, @Siphon125, @Siphon150, @Siphon200, @CommonSiphon,
                        @ContractualCapacity, @UsageConsumptionId, @BodySerial, {waterRegistration}, {sewageRegistration},  @operator, @ToDayDateJalali AS date_roz, @PostalCode,
                        @PhoneNumber, @MobileNumber, @NationalCode, oRadif, @Siphon5, @Siphon6, @Siphon7, @Siphon8, bill_id, m.VillageId, MOJAVZ,
                         c20, balansing, tmp_date_sabt, tmp_ask_ab, tmp_ask_fas, tmp_inst_ab,
                        tmp_inst_fas, tmp_g_inst_ab, tmp_g_inst_fas, tmp_date_sabt, @EmptyUnit, @GuildId, @HouseholdDateJalali--,@x,@y,@ToDayDateJalaliWithFragmentYear
                    FROM cte m
                    {installationSource}
                    WHERE 
                        m.town=@zoneId AND
                    	m.radif=@customerNumber 

                    SELECT CAST(SCOPE_IDENTITY() AS INT)";
        }
        private string GetInsertByPreviousRecordAndUseCurrentTechnicalQuery(string fromDbName, string insertToDbName)
        {
            return @$";With cte as
                    (
                    	Select Top 1 *
                    	From [{fromDbName}].dbo.arch_mem 
                    	Where 
                    		town=@zoneId AND
                    		radif=@customerNumber 
                    	Order By date_roz desc,id desc
                    )
                    INSERT INTO [{insertToDbName}].dbo.arch_mem(
                    	town, radif, par_no, eshtrak, name, family, father_nam, enshab, cod_enshab,
                    	tedad_vahd, tedad_mas, ted_khane, tedad_tej, date_sabt, arse, aian, aian_mas,
                    	aian_tej, ask_ab, inst_ab, ask_fas, inst_fas, address, pelak, bed_bes, edareh_k,
                    	hasf, n_ab, n_faz, noe_va, master_sif, sif_1, sif_2, sif_3, sif_4, sif_mosh_1,
                    	fix_mas, group1, serial_co, G_inst_ab, G_inst_fas, operator, date_roz, POST_COD,
                        PHONE_NO, MOBILE, MELI_COD, oRadif, sif_5, sif_6, sif_7, sif_8, bill_id, VillageId, MOJAVZ,
                    	c20, balansing, tmp_date_sabt, tmp_ask_ab, tmp_ask_fas, tmp_inst_ab,
                    	tmp_inst_fas, tmp_g_inst_ab, tmp_g_inst_fas, tmp_date_roz, Khali_s, Senf, date_KHANE--,x,y,DATEINS, 
                    )
                    SELECT 
                        town, radif, par_no, eshtrak, name, family, father_nam, @MeterDiameterId, cod_enshab,
                    	tedad_vahd, tedad_mas, ted_khane, tedad_tej, date_sabt, arse, aian, aian_mas,
                    	aian_tej, ask_ab, inst_ab, ask_fas, inst_fas, address, pelak, bed_bes, edareh_k,
                    	hasf, n_ab, n_faz, noe_va,  @MainSiphon, @Siphon100, @Siphon125, @Siphon150, @Siphon200, @CommonSiphon,
                    	fix_mas, group1, @BodySerial, G_inst_ab, G_inst_fas, {ReportLiterals.RayabOperator}, date_roz, POST_COD,
                        PHONE_NO, MOBILE, MELI_COD, oRadif, @Siphon5, @Siphon6, @Siphon7, @Siphon8, bill_id, m.VillageId, MOJAVZ,
                    	c20, balansing, tmp_date_sabt, tmp_ask_ab, tmp_ask_fas, tmp_inst_ab,
                    	tmp_inst_fas, tmp_g_inst_ab, tmp_g_inst_fas, tmp_date_roz, Khali_s, Senf, date_KHANE--,x,y,DATEINS, 
                    FROM cte m
                    WHERE 
                        m.town=@zoneId AND
                    	m.radif=@customerNumber 

                    SELECT CAST(SCOPE_IDENTITY() AS INT)";
        }
        private string GetInsertByPreviousRecordAndUseCurrentEstateQuery(string fromDbName, string insertToDbName)
        {
            return @$";With cte as
                    (
                    	Select Top 1 *
                    	From [{fromDbName}].dbo.arch_mem 
                    	Where 
                    		town=@zoneId AND
                    		radif=@customerNumber 
                    	Order By date_roz desc,id desc
                    )
                    INSERT INTO [{insertToDbName}].dbo.arch_mem(
                    	town, radif, par_no, eshtrak, name, family, father_nam, enshab, cod_enshab,
                    	tedad_vahd, tedad_mas, ted_khane, tedad_tej, date_sabt,  arse, aian, aian_mas,
                    	aian_tej, ask_ab, inst_ab, ask_fas, inst_fas, address, pelak, bed_bes, edareh_k,
                    	hasf, n_ab, n_faz, noe_va, master_sif, sif_1, sif_2, sif_3, sif_4, sif_mosh_1,
                    	fix_mas, group1, serial_co, G_inst_ab, G_inst_fas, operator, date_roz, POST_COD,
                        PHONE_NO, MOBILE, MELI_COD, oRadif, sif_5, sif_6, sif_7, sif_8, bill_id, VillageId, MOJAVZ,
                    	c20, balansing, tmp_date_sabt, tmp_ask_ab, tmp_ask_fas, tmp_inst_ab,
                    	tmp_inst_fas, tmp_g_inst_ab, tmp_g_inst_fas, tmp_date_roz, Khali_s, Senf, date_KHANE--,x,y,DATEINS, 
                    )
                    SELECT 
                        town, radif, par_no, eshtrak, name, family, father_nam, enshab,  @UsageSellId,
                    	@OtherUnit, @DomesticUnit, ted_khane, @CommertialUnit, @ToDayDateJalali, @Premises, @ImprovementOverall, @ImprovementDomestic,
                    	@ImprovementCommertial, ask_ab, inst_ab, ask_fas, inst_fas, address, pelak, bed_bes, edareh_k,
                    	hasf, n_ab, n_faz, noe_va, master_sif, sif_1, sif_2, sif_3, sif_4, sif_mosh_1,
                    	@ContractualCapacity, @UsageConsumptionId, serial_co, G_inst_ab, G_inst_fas, {ReportLiterals.RayabOperator}, @ToDayDateJalali, POST_COD,
                        PHONE_NO, MOBILE, MELI_COD, oRadif, sif_5, sif_6, sif_7, sif_8, bill_id, m.VillageId, MOJAVZ,
                    	c20, balansing, tmp_date_sabt, tmp_ask_ab, tmp_ask_fas, tmp_inst_ab,
                    	tmp_inst_fas, tmp_g_inst_ab, tmp_g_inst_fas, tmp_date_roz, @EmptyUnit, @GuildId, date_KHANE--,x,y,DATEINS, 
                    FROM cte m
                    WHERE 
                        m.town=@zoneId AND
                    	m.radif=@customerNumber 

                    SELECT CAST(SCOPE_IDENTITY() AS INT)";
        }
        private string GetInsertByPreviousRecordAndUseCurrentBranchTypeQuery(string fromDbName, string insertToDbName)
        {
            return @$";With cte as
                    (
                    	Select Top 1 *
                    	From [{fromDbName}].dbo.arch_mem 
                    	Where 
                    		town=@ZoneId AND
                    		radif=@CustomerNumber 
                    	Order By date_roz desc,id desc
                    )
                    INSERT INTO [{insertToDbName}].dbo.arch_mem(
                    	town, radif, par_no, eshtrak, name, family, father_nam, enshab, cod_enshab,
                    	tedad_vahd, tedad_mas, ted_khane, tedad_tej, date_sabt, arse, aian, aian_mas,
                    	aian_tej, ask_ab, inst_ab, ask_fas, inst_fas, address, pelak, bed_bes, edareh_k,
                    	hasf, n_ab, n_faz, noe_va, master_sif, sif_1, sif_2, sif_3, sif_4, sif_mosh_1,
                    	fix_mas, group1, serial_co, G_inst_ab, G_inst_fas, operator, date_roz, POST_COD,
                        PHONE_NO, MOBILE, MELI_COD, oRadif, sif_5, sif_6, sif_7, sif_8, bill_id, VillageId, MOJAVZ,
                    	c20, balansing, tmp_date_sabt, tmp_ask_ab, tmp_ask_fas, tmp_inst_ab,
                    	tmp_inst_fas, tmp_g_inst_ab, tmp_g_inst_fas, tmp_date_roz, Khali_s, Senf, date_KHANE--,x,y,DATEINS, 
                    )
                    SELECT 
                       town, radif, par_no, eshtrak, name, family, father_nam, enshab, cod_enshab,
                    	tedad_vahd, tedad_mas, ted_khane, tedad_tej, @ToDayDateJalali, arse, aian, aian_mas,
                    	aian_tej, ask_ab, inst_ab, ask_fas, inst_fas, address, pelak, bed_bes, edareh_k,
                    	hasf, n_ab, n_faz, @BranchTypeId, master_sif, sif_1, sif_2, sif_3, sif_4, sif_mosh_1,
                    	fix_mas, group1, serial_co, G_inst_ab, G_inst_fas, {ReportLiterals.RayabOperator}, @ToDayDateJalali, POST_COD,
                        PHONE_NO, MOBILE, MELI_COD, oRadif, sif_5, sif_6, sif_7, sif_8, bill_id, m.VillageId, MOJAVZ,
                    	c20, balansing, tmp_date_sabt, tmp_ask_ab, tmp_ask_fas, tmp_inst_ab,
                    	tmp_inst_fas, tmp_g_inst_ab, tmp_g_inst_fas, tmp_date_roz, Khali_s, Senf, date_KHANE--,x,y,DATEINS, 
                    FROM cte m
                    WHERE 
                        m.town=@ZoneId AND
                    	m.radif=@CustomerNumber 

                    SELECT CAST(SCOPE_IDENTITY() AS INT)";
        }
        private string GetInsertByPreviousRecordAndUseCurrentDeletionStateQuery(string fromDbName, string insertToDbName)
        {
            return @$";With cte as
                    (
                    	Select Top 1 *
                    	From [{fromDbName}].dbo.arch_mem 
                    	Where 
                    		town=@ZoneId AND
                    		radif=@CustomerNumber 
                    	Order By date_roz desc,id desc
                    )
                    INSERT INTO [{insertToDbName}].dbo.arch_mem(
                    	town, radif, par_no, eshtrak, name, family, father_nam, enshab, cod_enshab,
                    	tedad_vahd, tedad_mas, ted_khane, tedad_tej, date_sabt, arse, aian, aian_mas,
                    	aian_tej, ask_ab, inst_ab, ask_fas, inst_fas, address, pelak, bed_bes, edareh_k,
                    	hasf, n_ab, n_faz, noe_va, master_sif, sif_1, sif_2, sif_3, sif_4, sif_mosh_1,
                    	fix_mas, group1, serial_co, G_inst_ab, G_inst_fas, operator, date_roz, POST_COD,
                        PHONE_NO, MOBILE, MELI_COD, oRadif, sif_5, sif_6, sif_7, sif_8, bill_id, VillageId, MOJAVZ,
                    	c20, balansing, tmp_date_sabt, tmp_ask_ab, tmp_ask_fas, tmp_inst_ab,
                    	tmp_inst_fas, tmp_g_inst_ab, tmp_g_inst_fas, tmp_date_roz, Khali_s, Senf, date_KHANE--,x,y,DATEINS, 
                    )
                    SELECT 
                       town, radif, par_no, eshtrak, name, family, father_nam, enshab, cod_enshab,
                    	tedad_vahd, tedad_mas, ted_khane, tedad_tej, @ToDayDateJalali, arse, aian, aian_mas,
                    	aian_tej, ask_ab, inst_ab, ask_fas, inst_fas, address, pelak, bed_bes, edareh_k,
                    	@DeletionStateId, n_ab, n_faz, noe_va, master_sif, sif_1, sif_2, sif_3, sif_4, sif_mosh_1,
                    	fix_mas, group1, serial_co, G_inst_ab, G_inst_fas, {ReportLiterals.RayabOperator}, @ToDayDateJalali, POST_COD,
                        PHONE_NO, MOBILE, MELI_COD, oRadif, sif_5, sif_6, sif_7, sif_8, bill_id, m.VillageId, MOJAVZ,
                    	c20, balansing, tmp_date_sabt, tmp_ask_ab, tmp_ask_fas, tmp_inst_ab,
                    	tmp_inst_fas, tmp_g_inst_ab, tmp_g_inst_fas, tmp_date_roz, Khali_s, Senf, date_KHANE--,x,y,DATEINS, 
                    FROM cte m
                    WHERE 
                        m.town=@ZoneId AND
                    	m.radif=@CustomerNumber 

                    SELECT CAST(SCOPE_IDENTITY() AS INT)";
        }
        public async Task<int> InsertVillageAsync(string dbName, int zoneId, int customerNumber, int villageId, string today)
        {
            string command = GetContactOrVillageQuery(dbName, changeVillage: true);
            int? id = await _sqlConnection.QuerySingleAsync<int?>(command,
                new { zoneId, customerNumber, villageId, ToDayDateJalali = today }, _dbTransaction);
            if (id is null or <= 0)
                throw new InvalidCustomerCommandException(ExceptionLiterals.InvalidInsertArchmem);
            return id.Value;
        }

        private string GetContactOrVillageQuery(string dbName, bool changeVillage)
        {
            return @$";With cte as
                    (
                    	Select Top 1 *
                    	From [{dbName}].dbo.arch_mem 
                    	Where 
                    		town=@zoneId AND
                    		radif=@customerNumber 
                    	Order By date_roz desc,id desc
                    )
                    INSERT INTO [{dbName}].dbo.arch_mem(
                    	town, radif, par_no, eshtrak, name, family, father_nam, enshab, cod_enshab,
                    	tedad_vahd, tedad_mas, ted_khane, tedad_tej, date_sabt, arse, aian, aian_mas,
                    	aian_tej, ask_ab, inst_ab, ask_fas, inst_fas, address, pelak, bed_bes, edareh_k,
                    	hasf, n_ab, n_faz, noe_va, master_sif, sif_1, sif_2, sif_3, sif_4, sif_mosh_1,
                    	fix_mas, group1, serial_co, G_inst_ab, G_inst_fas, operator, date_roz, POST_COD,
                        PHONE_NO, MOBILE, MELI_COD, oRadif, sif_5, sif_6, sif_7, sif_8, bill_id, VillageId, MOJAVZ,
                    	c20, balansing, tmp_date_sabt, tmp_ask_ab, tmp_ask_fas, tmp_inst_ab,
                        tmp_inst_fas, tmp_g_inst_ab, tmp_g_inst_fas, tmp_date_roz, Khali_s, Senf, date_KHANE
                    )
                    SELECT 
                        town, radif, par_no, eshtrak, name, family, father_nam, enshab, cod_enshab,
                    	tedad_vahd, tedad_mas, ted_khane, tedad_tej, date_sabt, arse, aian, aian_mas,
                    	aian_tej, ask_ab, inst_ab, ask_fas, inst_fas, address, pelak, bed_bes, edareh_k,
                    	hasf, n_ab, n_faz, noe_va, master_sif, sif_1, sif_2, sif_3, sif_4, sif_mosh_1,
                    	fix_mas, group1, serial_co, G_inst_ab, G_inst_fas, {ReportLiterals.RayabOperator}, @ToDayDateJalali, POST_COD,
                        PHONE_NO, {(changeVillage ? "MOBILE" : "@MobileNumber")}, MELI_COD, oRadif, sif_5, sif_6, sif_7, sif_8, bill_id, {(changeVillage ? "@VillageId" : "m.VillageId")}, MOJAVZ,
                    	c20, balansing, tmp_date_sabt, tmp_ask_ab, tmp_ask_fas, tmp_inst_ab,
                        tmp_inst_fas, tmp_g_inst_ab, tmp_g_inst_fas, tmp_date_roz, Khali_s, Senf, date_KHANE
                    FROM cte m
                    WHERE 
                        m.town=@zoneId AND
                    	m.radif=@customerNumber 

                    SELECT CAST(SCOPE_IDENTITY() AS INT)";
        }
        private string GetInsertBranchTypeQuery(string dbName)
        {
            return @$";With cte as
                    (
                    	Select Top 1 *
                    	From [{dbName}].dbo.arch_mem 
                    	Where 
                    		town=@zoneId AND
                    		radif=@customerNumber 
                    	Order By date_roz desc,id desc
                    )
                    INSERT INTO [{dbName}].dbo.arch_mem(
                    	town, radif, par_no, eshtrak, name, family, father_nam, enshab, cod_enshab,
                    	tedad_vahd, tedad_mas, ted_khane, tedad_tej, date_sabt, arse, aian, aian_mas,
                    	aian_tej, ask_ab, inst_ab, ask_fas, inst_fas, address, pelak, bed_bes, edareh_k,
                    	hasf, n_ab, n_faz, noe_va, master_sif, sif_1, sif_2, sif_3, sif_4, sif_mosh_1,
                    	fix_mas, group1, serial_co, G_inst_ab, G_inst_fas, operator, date_roz, POST_COD,
                        PHONE_NO, MOBILE, MELI_COD, oRadif, sif_5, sif_6, sif_7, sif_8, bill_id, VillageId, MOJAVZ,
                    	c20, balansing, tmp_date_sabt, tmp_ask_ab, tmp_ask_fas, tmp_inst_ab,
                    	tmp_inst_fas, tmp_g_inst_ab, tmp_g_inst_fas, tmp_date_roz, Khali_s, Senf, date_KHANE--,x,y,DATEINS, 
                    )
                    SELECT 
                        town, radif, par_no, eshtrak, name, family, father_nam, enshab, cod_enshab,
                    	tedad_vahd, tedad_mas, ted_khane, tedad_tej, date_sabt, arse, aian, aian_mas,
                    	aian_tej, ask_ab, inst_ab, ask_fas, inst_fas, address, pelak, bed_bes, edareh_k,
                    	hasf, n_ab, n_faz, @BranchTypeId, master_sif, sif_1, sif_2, sif_3, sif_4, sif_mosh_1,
                    	fix_mas, group1, serial_co, G_inst_ab, G_inst_fas, {ReportLiterals.RayabOperator}, @ToDayDateJalali, POST_COD,
                        PHONE_NO, MOBILE, MELI_COD, oRadif, sif_5, sif_6, sif_7, sif_8, bill_id, m.VillageId, MOJAVZ,
                    	c20, balansing, tmp_date_sabt, tmp_ask_ab, tmp_ask_fas, tmp_inst_ab,
                    	tmp_inst_fas, tmp_g_inst_ab, tmp_g_inst_fas, tmp_date_roz, Khali_s, Senf, date_KHANE--,x,y,DATEINS,
                    FROM cte m
                    WHERE 
                        m.town=@zoneId AND
                    	m.radif=@customerNumber 

                    SELECT CAST(SCOPE_IDENTITY() AS INT)";
        }
        private string GetInsertHouseholdQuery(string dbName)
        {
            return @$";With cte as
                    (
                    	Select Top 1 *
                    	From [{dbName}].dbo.arch_mem 
                    	Where 
                    		town=@zoneId AND
                    		radif=@customerNumber 
                    	Order By date_roz desc,id desc
                    )
                    INSERT INTO [{dbName}].dbo.arch_mem(
                    	town, radif, par_no, eshtrak, name, family, father_nam, enshab, cod_enshab,
                    	tedad_vahd, tedad_mas, ted_khane, tedad_tej, date_sabt, arse, aian, aian_mas,
                    	aian_tej, ask_ab, inst_ab, ask_fas, inst_fas, address, pelak, bed_bes, edareh_k,
                    	hasf, n_ab, n_faz, noe_va, master_sif, sif_1, sif_2, sif_3, sif_4, sif_mosh_1,
                    	fix_mas, group1, serial_co, G_inst_ab, G_inst_fas, operator, date_roz, POST_COD,
                        PHONE_NO, MOBILE, MELI_COD, oRadif, sif_5, sif_6, sif_7, sif_8, bill_id, VillageId, MOJAVZ,
                    	c20, balansing, tmp_date_sabt, tmp_ask_ab, tmp_ask_fas, tmp_inst_ab,
                    	tmp_inst_fas, tmp_g_inst_ab, tmp_g_inst_fas, tmp_date_roz, Khali_s, Senf, date_KHANE--,x,y,DATEINS, 
                    )
                    SELECT 
                        town, radif, par_no, eshtrak, name, family, father_nam, enshab, cod_enshab,
                    	tedad_vahd, tedad_mas, @HouseholdNumber, tedad_tej, date_sabt, arse, aian, aian_mas,
                    	aian_tej, ask_ab, inst_ab, ask_fas, inst_fas, address, pelak, bed_bes, edareh_k,
                    	hasf, n_ab, n_faz, noe_va, master_sif, sif_1, sif_2, sif_3, sif_4, sif_mosh_1,
                    	fix_mas, group1, serial_co, G_inst_ab, G_inst_fas, {ReportLiterals.RayabOperator}, @ToDayDateJalali, POST_COD,
                        PHONE_NO, MOBILE, MELI_COD, oRadif, sif_5, sif_6, sif_7, sif_8, bill_id, m.VillageId, MOJAVZ,
                    	c20, balansing, tmp_date_sabt, tmp_ask_ab, tmp_ask_fas, tmp_inst_ab,
                    	tmp_inst_fas, tmp_g_inst_ab, tmp_g_inst_fas, tmp_date_roz, Khali_s, Senf, @HouseholdDateJalali--,x,y,DATEINS,
                    FROM cte m
                    WHERE 
                        m.town=@zoneId AND
                    	m.radif=@customerNumber 

                    SELECT CAST(SCOPE_IDENTITY() AS INT)";
        }
        private string GetInsertSubscriptionAssignmentQuery(string dbName)
        {
            return @$";With cte as
                        (
                    	    Select Top 1 *
                    	    From [{dbName}].dbo.arch_mem 
                    	    Where 
                    		    town=@zoneId AND
                    		    radif=@customerNumber 
                    	    Order By date_roz desc,id desc
                        )
                        INSERT INTO [{dbName}].dbo.arch_mem(
                    	    town, radif, par_no, eshtrak, name, family, father_nam, enshab, cod_enshab,
                    	    tedad_vahd, tedad_mas, ted_khane, tedad_tej, date_sabt, arse, aian, aian_mas,
                    	    aian_tej, ask_ab, inst_ab, ask_fas, inst_fas, address, pelak, bed_bes, edareh_k,
                    	    hasf, n_ab, n_faz, noe_va, master_sif, sif_1, sif_2, sif_3, sif_4, sif_mosh_1,
                    	    fix_mas, group1, serial_co, G_inst_ab, G_inst_fas, operator, date_roz, POST_COD,
                            PHONE_NO, MOBILE, MELI_COD, oRadif, sif_5, sif_6, sif_7, sif_8, bill_id, VillageId, MOJAVZ,
                    	    c20, balansing, tmp_date_sabt, tmp_ask_ab, tmp_ask_fas, tmp_inst_ab,
                    	    tmp_inst_fas, tmp_g_inst_ab, tmp_g_inst_fas, tmp_date_roz, Khali_s, Senf, date_KHANE--,x,y,DATEINS, 
                        )
                        SELECT 
                            town, radif, par_no, @ReadingNumber, name, family, father_nam, enshab, cod_enshab,
                    	    tedad_vahd, tedad_mas, ted_khane, tedad_tej, date_sabt, arse, aian, aian_mas,
                    	    aian_tej, ask_ab, inst_ab, ask_fas, inst_fas, @Address, pelak, bed_bes, edareh_k,
                    	    hasf, n_ab, n_faz, noe_va, master_sif, sif_1, sif_2, sif_3, sif_4, sif_mosh_1,
                    	    fix_mas, group1, serial_co, G_inst_ab, G_inst_fas, {ReportLiterals.RayabOperator}, @ToDayDateJalali, @PostalCode,
                            PHONE_NO, MOBILE, MELI_COD, oRadif, sif_5, sif_6, sif_7, sif_8, bill_id, m.VillageId, MOJAVZ,
                    	    c20, balansing, tmp_date_sabt, tmp_ask_ab, tmp_ask_fas, tmp_inst_ab,
                    	    tmp_inst_fas, tmp_g_inst_ab, tmp_g_inst_fas, tmp_date_roz, Khali_s, Senf, date_KHANE--,x,y,DATEINS,
                        FROM cte m
                        WHERE 
                            m.town=@zoneId AND
                    	    m.radif=@customerNumber 

                        SELECT CAST(SCOPE_IDENTITY() AS INT)";
        }
        private string GetInsertMeterInstallationDateQuery(string dbName)
        {
            return @$";With cte as
                        (
                    	    Select Top 1 *
                    	    From [{dbName}].dbo.arch_mem 
                    	    Where 
                    		    town=@zoneId AND
                    		    radif=@customerNumber 
                    	    Order By date_roz desc,id desc
                        )
                        INSERT INTO [{dbName}].dbo.arch_mem(
                    	    town, radif, par_no, eshtrak, name, family, father_nam, enshab, cod_enshab,
                    	    tedad_vahd, tedad_mas, ted_khane, tedad_tej, date_sabt, arse, aian, aian_mas,
                    	    aian_tej, ask_ab, inst_ab, ask_fas, inst_fas, address, pelak, bed_bes, edareh_k,
                    	    hasf, n_ab, n_faz, noe_va, master_sif, sif_1, sif_2, sif_3, sif_4, sif_mosh_1,
                    	    fix_mas, group1, serial_co, G_inst_ab, G_inst_fas, operator, date_roz, POST_COD,
                            PHONE_NO, MOBILE, MELI_COD, oRadif, sif_5, sif_6, sif_7, sif_8, bill_id, VillageId, MOJAVZ,
                    	    c20, balansing, tmp_date_sabt, tmp_ask_ab, tmp_ask_fas, tmp_inst_ab,
                    	    tmp_inst_fas, tmp_g_inst_ab, tmp_g_inst_fas, tmp_date_roz, Khali_s, Senf, date_KHANE--,x,y,DATEINS, 
                        )
                        SELECT 
                            town, radif, par_no, eshtrak, name, family, father_nam, enshab, cod_enshab,
                    	    tedad_vahd, tedad_mas, ted_khane, tedad_tej, date_sabt, arse, aian, aian_mas,
                            aian_tej, installation.WaterRequest, installation.WaterPhysical, installation.SewageRequest, installation.SewagePhysical, address, pelak, bed_bes, edareh_k,
                    	    hasf, n_ab, n_faz, noe_va, master_sif, sif_1, sif_2, sif_3, sif_4, sif_mosh_1,
                            fix_mas, group1, serial_co, installation.WaterRegistration, installation.SewageRegistration, {ReportLiterals.RayabOperator}, @ToDayDateJalali, POST_COD,
                            PHONE_NO, MOBILE, MELI_COD, oRadif, sif_5, sif_6, sif_7, sif_8, bill_id, m.VillageId, MOJAVZ,
                    	    c20, balansing, tmp_date_sabt, tmp_ask_ab, tmp_ask_fas, tmp_inst_ab,
                    	    tmp_inst_fas, tmp_g_inst_ab, tmp_g_inst_fas, tmp_date_roz, Khali_s, Senf, date_KHANE--,x,y,DATEINS,
                        FROM cte m
                        {GetCurrentInstallationDatesSource(dbName, includeRequestDates: true)}
                        WHERE 
                            m.town=@zoneId AND
                    	    m.radif=@customerNumber 

                        SELECT CAST(SCOPE_IDENTITY() AS INT)";
        }
        private static string GetCurrentInstallationDatesSource(string dbName, bool includeRequestDates = false)
        {
            string requestDates = includeRequestDates ? ", currentMember.ask_ab AS WaterRequest, currentMember.ask_fas AS SewageRequest" : string.Empty;
            return @$"CROSS APPLY (
                        SELECT currentMember.inst_ab AS WaterPhysical, currentMember.inst_fas AS SewagePhysical,
                               currentMember.G_inst_ab AS WaterRegistration, currentMember.G_inst_fas AS SewageRegistration{requestDates}
                        FROM [{dbName}].dbo.members currentMember
                        WHERE currentMember.id=@id AND TRIM(currentMember.bill_id)=@billId
                          AND currentMember.town=m.town AND currentMember.radif=m.radif
                    ) installation";
        }
        private string GetInsertEmptyUnitQuery(string dbName)
        {
            return @$";With cte as
                        (
                    	    Select Top 1 *
                    	    From [{dbName}].dbo.arch_mem 
                    	    Where 
                    		    town=@zoneId AND
                    		    radif=@customerNumber 
                    	    Order By date_roz desc,id desc
                        )
                        INSERT INTO [{dbName}].dbo.arch_mem(
                    	    town, radif, par_no, eshtrak, name, family, father_nam, enshab, cod_enshab,
                    	    tedad_vahd, tedad_mas, ted_khane, tedad_tej, date_sabt, arse, aian, aian_mas,
                    	    aian_tej, ask_ab, inst_ab, ask_fas, inst_fas, address, pelak, bed_bes, edareh_k,
                    	    hasf, n_ab, n_faz, noe_va, master_sif, sif_1, sif_2, sif_3, sif_4, sif_mosh_1,
                    	    fix_mas, group1, serial_co, G_inst_ab, G_inst_fas, operator, date_roz, POST_COD,
                            PHONE_NO, MOBILE, MELI_COD, oRadif, sif_5, sif_6, sif_7, sif_8, bill_id, VillageId, MOJAVZ,
                    	    c20, balansing, tmp_date_sabt, tmp_ask_ab, tmp_ask_fas, tmp_inst_ab,
                    	    tmp_inst_fas, tmp_g_inst_ab, tmp_g_inst_fas, tmp_date_roz, Khali_s, Senf, date_KHANE--,x,y,DATEINS, 
                        )
                        SELECT 
                            town, radif, par_no, eshtrak, name, family, father_nam, enshab, cod_enshab,
                    	    tedad_vahd, tedad_mas, ted_khane, tedad_tej, date_sabt, arse, aian, aian_mas,
                    	    aian_tej, ask_ab, inst_ab, ask_fas, inst_fas, address, pelak, bed_bes, edareh_k,
                    	    hasf, n_ab, n_faz, noe_va, master_sif, sif_1, sif_2, sif_3, sif_4, sif_mosh_1,
                    	    fix_mas, group1, serial_co, G_inst_ab, G_inst_fas, {ReportLiterals.RayabOperator}, @ToDayDateJalali, POST_COD,
                            PHONE_NO, MOBILE, MELI_COD, oRadif, sif_5, sif_6, sif_7, sif_8, bill_id, m.VillageId, MOJAVZ,
                    	    c20, balansing, tmp_date_sabt, tmp_ask_ab, tmp_ask_fas, tmp_inst_ab,
                    	    tmp_inst_fas, tmp_g_inst_ab, tmp_g_inst_fas, tmp_date_roz, @EmptyUnit, Senf, date_KHANE--,x,y,DATEINS,
                        FROM cte m
                        WHERE 
                            m.town=@zoneId AND
                    	    m.radif=@customerNumber 

                        SELECT CAST(SCOPE_IDENTITY() AS INT)";
        }
        private string GetInsertDeletionStateQuery(string dbName)
        {
            return @$";With cte as
                    (
                    	Select Top 1 *
                    	From [{dbName}].dbo.arch_mem 
                    	Where 
                    		town=@zoneId AND
                    		radif=@customerNumber 
                    	Order By date_roz desc,id desc
                    )
                    INSERT INTO [{dbName}].dbo.arch_mem(
                    	town, radif, par_no, eshtrak, name, family, father_nam, enshab, cod_enshab,
                    	tedad_vahd, tedad_mas, ted_khane, tedad_tej, date_sabt, arse, aian, aian_mas,
                    	aian_tej, ask_ab, inst_ab, ask_fas, inst_fas, address, pelak, bed_bes, edareh_k,
                    	hasf, n_ab, n_faz, noe_va, master_sif, sif_1, sif_2, sif_3, sif_4, sif_mosh_1,
                    	fix_mas, group1, serial_co, G_inst_ab, G_inst_fas, operator, date_roz, POST_COD,
                        PHONE_NO, MOBILE, MELI_COD, oRadif, sif_5, sif_6, sif_7, sif_8, bill_id, VillageId, MOJAVZ,
                    	c20, balansing, tmp_date_sabt, tmp_ask_ab, tmp_ask_fas, tmp_inst_ab,
                    	tmp_inst_fas, tmp_g_inst_ab, tmp_g_inst_fas, tmp_date_roz, Khali_s, Senf, date_KHANE--,x,y,DATEINS, 
                    )
                    SELECT 
                        town, radif, par_no, eshtrak, name, family, father_nam, enshab, cod_enshab,
                    	tedad_vahd, tedad_mas, ted_khane, tedad_tej, date_sabt, arse, aian, aian_mas,
                    	aian_tej, ask_ab, inst_ab, ask_fas, inst_fas, address, pelak, bed_bes, edareh_k,
                    	@deletionStateId, n_ab, n_faz, noe_va, master_sif, sif_1, sif_2, sif_3, sif_4, sif_mosh_1,
                    	fix_mas, group1, serial_co, G_inst_ab, G_inst_fas, operator, @ToDayDateJalali, POST_COD,
                        PHONE_NO, MOBILE, MELI_COD, oRadif, sif_5, sif_6, sif_7, sif_8, bill_id, m.VillageId, MOJAVZ,
                    	c20, balansing, tmp_date_sabt, tmp_ask_ab, tmp_ask_fas, tmp_inst_ab,
                    	tmp_inst_fas, tmp_g_inst_ab, tmp_g_inst_fas, tmp_date_roz, Khali_s, Senf, date_KHANE--,x,y,DATEINS,
                    FROM cte m
                    WHERE 
                        m.town=@zoneId AND
                    	m.radif=@customerNumber 

                    SELECT ISNULL(CAST(SCOPE_IDENTITY() AS INT),-1)";
        }
    }
}
