using Aban360.ClaimPool.Domain.Features.Request.Dto.Commands;
using Aban360.ClaimPool.Domain.Features.Request.Dto.Queries;
using Aban360.ClaimPool.Persistence.Constants.Literals;
using Aban360.Common.Exceptions;
using Aban360.Common.Extensions;
using Dapper;
using System.Data;

namespace Aban360.ClaimPool.Persistence.Features.Request.Commands.Implementations
{
    public sealed class KartCommandService
    {
        private readonly IDbConnection _connection;
        private readonly IDbTransaction _transaction;
        string _karten75TableName = "karten75";
        string _kartTableName = "kart";
        public KartCommandService(
            IDbConnection connection,
            IDbTransaction transaction)
        {
            _connection = connection;
            _connection.NotNull(nameof(connection));

            _transaction = transaction;
            _transaction.NotNull(nameof(transaction));
        }

        public async Task<long> GetRequestPayableAsync(TrackingOutputDto tracking, string dbName)
        {
            string sql = $"""
                SELECT COALESCE(SUM(CAST(jam_ha AS bigint)), 0)
                FROM [{dbName}].dbo.kart WITH (UPDLOCK, HOLDLOCK)
                WHERE town = @ZoneId AND par_no = @StringTrackNumber
                """;
            return await _connection.QuerySingleAsync<long>(sql, tracking, _transaction);
        }

        public async Task ValidateRequestInstallmentsAsync(TrackingOutputDto tracking, string dbName)
        {
            long payable = await GetRequestPayableAsync(tracking, dbName);
            string sql = $"""
                SELECT SUM(CAST(pard AS bigint))
                FROM [{dbName}].dbo.ghest WITH (UPDLOCK, HOLDLOCK)
                WHERE town = @ZoneId AND par_no = @StringTrackNumber
                """;
            long? installments = await _connection.QuerySingleAsync<long?>(sql, tracking, _transaction);
            if (!installments.HasValue)
                throw new InvalidTrackingException(Aban360.Common.Literals.ExceptionLiterals.InvalidEmpyInstallment);
            if (installments.Value != payable)
                throw new InvalidTrackingException(Aban360.Common.Literals.ExceptionLiterals.InstallmentTotalMismatch(installments.Value, payable));
        }

        public async Task FinalizeRequestAsync(string dbName, TrackingOutputDto tracking, MoshtrakOutputDto request)
        {
            string sql = $"""
                INSERT INTO [{dbName}].dbo.karten75
                    (town, radif, eshtrak, par_no, serial, [date], mohlat, cod_takh, pard, takhfif,
                     pard_n, pard_g, jam_ha, [type], noe_bed, ser, enshab, siphon, cod_enshab, sabt,
                     kol_hasene, total, pish_gest, JGEST_FA, pish_fa, drsd_gest, tedad_gest, ghest,
                     date_bank, date_sabt, [operator], tedad_mas, tedad_tej, tedad_vahd, cat_cod, ICT_CO, barge)
                SELECT town, @CustomerNumber, COALESCE(NULLIF(@ReadingNumber, ''), eshtrak), par_no, serial, [date], mohlat, cod_takh, pard, takhfif,
                     pard_n, pard_g, jam_ha, [type], noe_bed, ser, enshab, siphon, cod_enshab, sabt,
                     kol_hasene, total, pish_gest, JGEST_FA, pish_fa, drsd_gest, tedad_gest, ghest,
                     date_bank, date_sabt, [operator], tedad_mas, tedad_tej, tedad_vahd, cat_cod, ICT_CO, barge
                FROM [{dbName}].dbo.kart WITH (UPDLOCK, HOLDLOCK)
                WHERE town = @ZoneId AND par_no = @StringTrackNumber;

                DECLARE @Rows int = @@ROWCOUNT;
                IF @Rows = 0 RETURN;

                INSERT INTO CustomerWarehouse.dbo.RequestBillDetails
                    (TrackNumber, ZoneId, CustomerNumber, TypeId, ItemId, ItemTitle, Amount, BillId,
                     DomesticCount, CommercialCount, OtherCount, ContractualCapacity, OffAmount, OffTitle,
                     FinalAmount, RegisterDate, ZoneTitle, TypeCode, UsageId, UsageTitle, PayId)
                SELECT k.par_no, k.town, @CustomerNumber, m.Title, k.noe_bed, i.C1, k.pard, @BillId,
                       k.tedad_mas, k.tedad_tej, k.tedad_vahd, @ContractualCapacity,
                       IIF(k.[type] = 3, 0, k.takhfif), ISNULL(d.C1, N''),
                       -- Match the nightly ETL calculation; jam_ha remains unchanged in the regional archive.
                       IIF(k.[type] IN (3, 5), -1 * k.pard, k.pard) - IIF(k.[type] = 3, 0, k.takhfif),
                       k.[date], @ZoneTitle, m.RequestBillDetailsId, k.cod_enshab, u.C1,
                       (SELECT g.sh_pard1 FROM [{dbName}].dbo.ghest g
                        WHERE g.town = @ZoneId AND g.par_no = @StringTrackNumber AND g.no_gest = 0)
                FROM [{dbName}].dbo.kart k
                LEFT JOIN Db70.dbo.ModifyType m ON m.Karten75Id = k.[type]
                LEFT JOIN Db70.dbo.T100 i ON i.C0 = k.noe_bed
                LEFT JOIN Db70.dbo.T15 d ON d.C0 = k.cod_takh
                LEFT JOIN Db70.dbo.T41 u ON u.C0 = k.cod_enshab
                WHERE k.town = @ZoneId AND k.par_no = @StringTrackNumber;

                IF @@ROWCOUNT <> @Rows THROW 51001, 'Request bill detail count mismatch.', 1;

                DELETE FROM [{dbName}].dbo.kart
                WHERE town = @ZoneId AND par_no = @StringTrackNumber;
                IF @@ROWCOUNT <> @Rows THROW 51002, 'Request kart count mismatch.', 1;
                """;
            await _connection.ExecuteAsync(sql, new
            {
                request.ZoneId, request.CustomerNumber, request.ReadingNumber, request.ContractualCapacity,
                tracking.StringTrackNumber, tracking.BillId, tracking.ZoneTitle
            }, _transaction);
        }

        public async Task Insert(KartInsertDto inputDto, bool isKarten75, string dbName)
        {
            string tableName = GetTableName(isKarten75);
            string command = GetInsertCommand(dbName, tableName);
            int rowEffected = await _connection.ExecuteAsync(command, inputDto, _transaction);
            if (rowEffected <= 0)
            {
                throw new InvalidTrackingException(ExceptionLiterals.InvalidInsertKart);
            }
        }
        public async Task Insert(IEnumerable<KartInsertDto> inputDto, bool isKarten75, string dbName)
        {
            string tableName = GetTableName(isKarten75);
            string command = GetInsertCommand(dbName, tableName);
            int rowEffected = await _connection.ExecuteAsync(command, inputDto, _transaction);
            if (rowEffected != (inputDto?.Count() ?? 0))
            {
                throw new InvalidTrackingException(ExceptionLiterals.InvalidInsertKart);
            }
        }
        public async Task RemoveRequestRowsAsync(string stringTrackNumber, int zoneId, string dbName)
        {
            string sql = $"DELETE FROM [{dbName}].dbo.kart WHERE par_no = @StringTrackNumber AND town = @ZoneId";
            await _connection.ExecuteAsync(sql, new { StringTrackNumber = stringTrackNumber, ZoneId = zoneId }, _transaction);
        }

        public async Task Remove(string stringTrackNumber, string dbName)
        {
            string command = GetRemoveCommand(dbName);
            int rowEffected = await _connection.ExecuteAsync(command, new { stringTrackNumber }, _transaction);
        }
        public async Task Remove(KartRemoveDto input, string dbName)
        {
            string command = GetRemoveByIdAndSerialCommand(dbName);
            int rowEffected = await _connection.ExecuteAsync(command, input, _transaction);
            if (rowEffected <= 0)
            {
                throw new InvalidTrackingException(ExceptionLiterals.InvalidRemoveKart);
            }
        }

        public async Task<long> RemoveManualItemAsync(int id, int serial, int zoneId, string stringTrackNumber, string dbName)
        {
            // Return the amount of the actual deleted row, not a separate, potentially stale lookup.
            string command = $"""
                DECLARE @Deleted TABLE (Amount bigint);
                DELETE FROM [{dbName}].dbo.kart
                OUTPUT DELETED.jam_ha INTO @Deleted (Amount)
                WHERE id = @Id AND Serial = @Serial AND town = @ZoneId AND par_no = @StringTrackNumber;
                SELECT Amount FROM @Deleted;
                """;
            long? removedAmount = await _connection.QuerySingleOrDefaultAsync<long?>(command,
                new { Id = id, Serial = serial, ZoneId = zoneId, StringTrackNumber = stringTrackNumber }, _transaction);
            if (!removedAmount.HasValue)
            {
                throw new InvalidTrackingException("آیتم دستی موردنظر متعلق به این پرونده نیست یا قبلاً حذف شده است.");
            }
            return removedAmount.Value;
        }
        public async Task Remove(IEnumerable<KartRemoveByIdDto> inputDto, string dbName)
        {
            string command = GetRemoveByIdAndCustomerNumberCommand(dbName);
            int rowEffected = await _connection.ExecuteAsync(command, inputDto, _transaction);
            if (rowEffected != (inputDto?.Count() ?? 0))
            {
                throw new InvalidTrackingException(ExceptionLiterals.InvalidRemoveKart);
            }
        }
        public async Task Remove(KartRemoveByIdDto inputDto, string dbName)
        {
            string command = GetRemoveByIdAndCustomerNumberCommand(dbName);
            int rowEffected = await _connection.ExecuteAsync(command, inputDto, _transaction);
            if (rowEffected <= 0)
            {
                throw new InvalidTrackingException(ExceptionLiterals.InvalidRemoveKart);
            }
        }
        public async Task Remove(KartRemoveByConditionDto input, string dbName)
        {
            string command = GetRemoveByConditionCommand(dbName);
            int rowEffected = await _connection.ExecuteAsync(command, input, _transaction);
            if (rowEffected <= 0)
            {
                throw new InvalidTrackingException(ExceptionLiterals.InvalidRemoveKart);
            }
        }
        public async Task Update(KartInstallmentUpdateDto inputDto, string dbName)
        {
            string command = GetUpdateInstallmentCommand(dbName);
            int rowEffected = await _connection.ExecuteAsync(command, inputDto, _transaction);
            if (rowEffected <= 0)
            {
                throw new InvalidTrackingException(ExceptionLiterals.InvalidUpdateInstallmentKart);
            }
        }

        private string GetTableName(bool isKarten75) => isKarten75 ? _karten75TableName : _kartTableName;
        private string GetInsertCommand(string dbName, string tableName)
        {
            return $@"Insert Into  [{dbName}].dbo.{tableName} 
                    	(town,radif,eshtrak,par_no,serial,
                    	date,mohlat,cod_takh,pard,takhfif,
                    	pard_n,pard_g,jam_ha,type,noe_bed,
                    	ser,enshab,siphon,cod_enshab,sabt,
                    	kol_hasene,total,pish_gest,JGEST_FA,pish_fa,
                    	drsd_gest,tedad_gest,ghest,date_bank,date_sabt,
                    	operator,tedad_mas,tedad_tej,tedad_vahd,cat_cod,
                    	ICT_CO,barge)
                    Values
                    	(@ZoneId ,@CustomerNumber ,@ReadingNumber  ,@StringTrackNumber ,@Serial ,
                    	@CurrentDateJalali ,@DueDateJalali ,@DiscountTypeId ,@Amount  ,@DiscountAmount ,
                    	@PardN ,@PardG ,@Sum ,@Type ,@AmountItemId ,
                    	@Ser ,@MeterDiameterId ,@SiphonId ,@UsageId ,@IsRegister  ,
                    	@TotalServicesAmount ,@TotalServicesAmount ,@FirstInstallment ,@JGEST_FA ,@PishFa ,
                    	@InstallmentPercent ,@InstallmentCount ,@Installment ,@BankDateJalali ,0 ,
                    	@Operator ,@DomesticUnit  ,@CommercialUnit ,@OtherUnit ,@KartTypeId ,
                    	@InsertedBy ,@Barge)";
        }
        private string GetRemoveCommand(string dbName)
        {
            return $@"Delete [{dbName}].dbo.kart 
                    Where par_no=@stringTrackNumber";
        }
        private string GetRemoveByIdAndSerialCommand(string dbName)
        {
            return $@"Delete [{dbName}].dbo.kart 
                    Where 
                        id=@id AND
                        Serial=@serial";
        }
        private string GetRemoveByIdAndCustomerNumberCommand(string dbName)
        {
            return $@"Delete [{dbName}].dbo.kart 
                    Where 
                        id=@Id AND
                        radif=@CustomerNumber AND
                        town=@ZoneId ";
        }
        private string GetRemoveByConditionCommand(string dbName)
        {
            return $@";With Cte As(
                    	Select Top 1 *
                    	From [{dbName}].dbo.karten75 
                    	Where 
                    		radif=@CustomerNumber AND
                    		town=@ZoneId AND
                    	    date=@RegisterDateJalali AND
                    		pard=@Amount AND
                    		type=@TypeCode AND 
                    		noe_bed=@ItemId
                    )
                    Delete Cte ";
        }
        private string GetUpdateInstallmentCommand(string dbName)
        {
            return $@"Update[{dbName}].dbo.kart 
                    Set
                    	pard_n = pard * @CashPercent ,
                    	pard_g = pard * @UncashPercent ,
                    	pish_gest = @FirstInstallment ,
                    	drsd_gest = @InstallmentPercent ,
                    	tedad_gest = @InstallmentCount,
                    	ghest = @Installment  ,
                    	ICT_CO = @InsertedBy ,
                        operator = @Operator
                    Where       
                        par_no = @StringTrackNumber AND
                        town = @ZoneId ";
        }
    }
}
