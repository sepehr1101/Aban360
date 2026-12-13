using Aban360.Common.Exceptions;
using Aban360.Common.Extensions;
using Aban360.Common.Literals;
using Aban360.OldCalcPools.Domain.Features.WaterReturn.Dto.Commands;
using Dapper;
using System.Data;

namespace Aban360.OldCalcPool.Persistence.Features.WaterReturn.Command.Implementations
{
    public sealed class AutoBackCommandService //: AbstractBaseConnection, IAutoBackCommandService
    {
        private readonly IDbConnection _connection;
        private readonly IDbTransaction _transaction;
        public AutoBackCommandService(
            IDbConnection connection,
            IDbTransaction transaction)
        {
            _connection = connection;
            _connection.NotNull(nameof(connection));

            _transaction = transaction;
            _transaction.NotNull(nameof(transaction));
        }

        public async Task Create(AutoBackCreateDto input, string dbName, bool isAtlas)
        {
            string query = GetCreateCommand(dbName, isAtlas);
            await _connection.ExecuteScalarAsync(query, input, _transaction);
        }
        public async Task Create(IEnumerable<AutoBackCreateDto> input, string dbName, bool isAtlas)
        {
            string query = GetCreateCommand(dbName, isAtlas);

            int recordCount = await _connection.ExecuteAsync(query, input, _transaction);
            if (recordCount <= 0)
            {
                throw new ReturnedBillException(ExceptionLiterals.InvalidSaveReturn);
            }
        }
        public async Task UpdateIsConfirmed(int confirmedNumber, string dbName)
        {
            string query = GetIsConfirmedUpdateCommand(dbName);
            int recordEffected = await _connection.ExecuteAsync(query, new { confirmedNumber }, _transaction);
            if (recordEffected != 3)
            {
                throw new ReturnedBillException(ExceptionLiterals.InvalidConfirmedNumber);
            }
        }
        public async Task UpdateIsDeleted(int confirmedNumber, string dbName)
        {
            string query = GetIsDeletedUpdateCommand(dbName);
            int recordEffected = await _connection.ExecuteAsync(query, new { confirmedNumber }, _transaction);
            if (recordEffected != 3)
            {
                throw new ReturnedBillException(ExceptionLiterals.InvalidConfirmedNumber);
            }
        }

        private string GetCreateCommand(string dbName, bool isAtlas)
        {
            string isAtlasField = isAtlas ? ", Description, IsConfirmed, IsDeleted, TransactionKind, ModifyCauseId, ModifyCauseTitle" : string.Empty;
            string isAtlasParm = isAtlas ? ", @Description, 0, 0, @TransactionKind, @ModifyCauseId, @ModifyCauseTitle" : string.Empty;
            


            return @$"INSERT INTO [{dbName}].dbo.[autoback]
                    (
                        town, radif, eshtrak, barge, pri_no, today_no, pri_date, today_date,
                        abon_fas, fas_baha, ab_baha, ztadil, masraf, shahrdari, modat, date_bed,
                        jalase_no, mohlat, baha, abon_ab, pard, jam, cod_vas, ghabs, del, type,
                        cod_enshab, enshab, elat, serial, ser, zaribfasl, ab_10, ab_20,
                        tedad_vahd, ted_khane, tedad_mas, tedad_tej, noe_va, jarime, masjar,
                        sabt, rate, operator, mamor, taviz_date, zarib_cntr, zabresani,
                        zarib_d, tafavot, mas_hadar, ab_hadar, range_mas, taf_back, ted_ghabs,
                        TAB_ABN_A, TAB_ABN_F, TABS_FA, bodjeh, FAZ,
                        tmp_pri_date, tmp_today_date, tmp_date_bed, tmp_mohlat, tmp_taviz_date {isAtlasField} 
                    )
                    VALUES
                    (   
                        @Town, @Radif, @Eshtrak, @Barge, @PriNo, @TodayNo, @PriDate, @TodayDate,
                        @AbonFas, @FasBaha, @AbBaha, @Ztadil, @Masraf, @Shahrdari, @Modat, @DateBed,
                        @JalaseNo, @Mohlat, @Baha, @AbonAb, @Pard, @Jam, @CodVas, @Ghabs, @Del, @Type,
                        @CodEnshab, @Enshab, @Elat, @Serial, @Ser, @ZaribFasl, @Ab10, @Ab20,
                        @TedadVahd, @TedKhane, @TedadMas, @TedadTej, @NoeVa, @Jarime, @Masjar,
                        @Sabt, @Rate, @Operator, @Mamor, @TavizDate, @ZaribCntr, @Zabresani,
                        @ZaribD, @Tafavot, @MasHadar, @AbHadar, @RangeMas, @TafBack, @TedGhabs,
                        @TabAbnA, @TabAbnF, @TabsFa, @Bodjeh, @Faz,
                        @TmpPriDate, @TmpTodayDate, @TmpDateBed, @TmpMohlat, @TmpTavizDate {isAtlasParm}
                    );";
        }
        private string GetIsConfirmedUpdateCommand(string dbName)
        {
            return $@"Update [{dbName}].dbo.autoback
                    Set IsConfirmed=1
                    Where jalase_no=@confirmedNumber
                        AND (IsConfirmed=0 OR IsConfirmed IS NULL)";
        }
        private string GetIsDeletedUpdateCommand(string dbName)
        {
            return $@"Update [{dbName}].dbo.autoback
                    Set IsDeleted=1
                    Where jalase_no=@confirmedNumber";
        }
    }
}
