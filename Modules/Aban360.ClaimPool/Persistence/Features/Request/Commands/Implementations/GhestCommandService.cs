using Aban360.ClaimPool.Domain.Features.Request.Dto.Commands;
using Aban360.ClaimPool.Persistence.Constants.Literals;
using Aban360.Common.Exceptions;
using Aban360.Common.Extensions;
using CommonLiterals = Aban360.Common.Literals.CommonLiterals;
using CommonExceptionLiterals = Aban360.Common.Literals.ExceptionLiterals;
using Dapper;
using System.Data;

namespace Aban360.ClaimPool.Persistence.Features.Request.Queries.Implementations
{
    public sealed class GhestCommandService
    {
        private readonly IDbConnection _connection;
        private readonly IDbTransaction _transaction;
        public GhestCommandService(
            IDbConnection connection,
            IDbTransaction transaction)
        {
            _connection = connection;
            _connection.NotNull(nameof(connection));

            _transaction = transaction;
            _transaction.NotNull(nameof(transaction));
        }


        public async Task Insert(IEnumerable<GhestInsertDto> inputDto, string dbName)
        {
            string command = GetInsertCommand(dbName);
            int recordCount = await _connection.ExecuteAsync(command, inputDto, _transaction);
            if (recordCount <= 0)
            {
                throw new InvalidBillCommandException(ExceptionLiterals.InvalidInsertGhest);
            }
        }
        public async Task Insert(GhestInsertDto inputDto, string dbName)
        {
            string command = GetInsertCommand(dbName);
            int recordCount = await _connection.ExecuteAsync(command, inputDto, _transaction);
            if (recordCount <= 0)
            {
                throw new InvalidBillCommandException(ExceptionLiterals.InvalidInsertGhest);
            }
        }
        public async Task RemoveRequestRowsAsync(string stringTrackNumber, int zoneId, string dbName)
        {
            string sql = $"DELETE FROM [{dbName}].dbo.ghest WHERE par_no = @StringTrackNumber AND town = @ZoneId";
            await _connection.ExecuteAsync(sql, new { StringTrackNumber = stringTrackNumber, ZoneId = zoneId }, _transaction);
        }

        public async Task Remove(string stringTrackNumber, string dbName)
        {
            string command = GetRemoveByStringTrackNumber(dbName);
            int recordCount = await _connection.ExecuteAsync(command, new { stringTrackNumber }, _transaction);
            //if (recordCount <= 0)
            //{
            //    throw new InvalidBillCommandException(ExceptionLiterals.InvalidDeleteGhest);
            //}
        }
        public async Task Update(GhestUpdateDto inputdto, string dbName)
        {
            string command = GetUpdateCommand(dbName);
            int recordCount = await _connection.ExecuteAsync(command, inputdto, _transaction);
            //if (recordCount <= 0)
            //{
            //    throw new InvalidBillCommandException(ExceptionLiterals.InvalidUpdateGhest);
            //}
        }

        public async Task UpdateManualAmountAsync(GhestUpdateDto input, int zoneId, string dbName)
        {
            // Read the current amount under the same transaction so simultaneous edits cannot lose money.
            string selectCommand = $"""
                SELECT TOP (2) pard Amount, TRIM(sh_ghabs1) BillId, no_gest Queue
                FROM [{dbName}].dbo.ghest WITH (UPDLOCK, HOLDLOCK)
                WHERE town = @ZoneId AND par_no = @StringTrackNumber;
                """;
            List<ManualInstallment> installments = (await _connection.QueryAsync<ManualInstallment>(selectCommand,
                new { ZoneId = zoneId, input.StringTrackNumber }, _transaction)).ToList();
            if (installments.Count == 0)
            {
                throw new InvalidBillCommandException(ExceptionLiterals.InvalidUpdateGhest);
            }
            if (installments.Count != 1 || installments[0].Queue != 0)
            {
                throw new InvalidInstallmentException("پرونده قسط‌بندی شده است؛ ابتدا پرونده را دوباره محاسبه کنید، سپس آیتم دستی را تغییر دهید و اقساط را مجدداً تنظیم کنید.");
            }

            ManualInstallment installment = installments[0];
            if (!installment.Amount.HasValue)
            {
                throw new InvalidBillCommandException(ExceptionLiterals.InvalidUpdateGhest);
            }
            if (string.IsNullOrWhiteSpace(installment.BillId))
            {
                throw new InvalidBillIdException(CommonExceptionLiterals.InvalidBillId);
            }

            long payable = checked(installment.Amount.Value + input.Amount);
            string paymentId = payable < 0 ? string.Empty : TransactionIdGenerator.GeneratePaymentId(payable,
                installment.BillId.Trim(), $"{CommonLiterals.BranchPayIdUniqueCode}00");
            string updateCommand = $"""
                UPDATE [{dbName}].dbo.ghest
                SET pard = @Payable, sh_pard1 = @PaymentId
                WHERE town = @ZoneId AND par_no = @StringTrackNumber AND no_gest = 0;
                """;
            int recordCount = await _connection.ExecuteAsync(updateCommand,
                new { Payable = payable, PaymentId = paymentId, ZoneId = zoneId, input.StringTrackNumber }, _transaction);
            if (recordCount != 1)
            {
                throw new InvalidBillCommandException(ExceptionLiterals.InvalidUpdateGhest);
            }
        }

        private sealed class ManualInstallment
        {
            public long? Amount { get; set; }
            public string? BillId { get; set; }
            public int? Queue { get; set; }
        }


        private string GetInsertCommand(string dbName)
        {
            return $@"Insert Into [{dbName}].dbo.ghest(
                    	town,radif_g,par_no,idntify,
                    	cod1,cod2,cod3,barge_g,
                    	pard,type,noe_bed,date,no_gest,
                    	mohlat,ICT_CO,sh_ghabs1,sh_pard1)
                    Values(
                        @ZoneId ,@CustomerNumber ,@StringTrackNumber ,@Identify ,
                        @Cod1 ,@Cod2 ,@Cod3 ,@Barge ,
                        @Payable ,@Type ,0 ,@CurrentDateJalali ,@InstallmentNumber ,
                        @DueDateJalali ,@InsertBy ,@BillId ,@PaymentId )";
        }
        private string GetRemoveByStringTrackNumber(string dbName)
        {
            return $@"Delete [{dbName}].dbo.ghest 
                    Where par_no=@stringTrackNumber";
        }
        private string GetUpdateCommand(string dbName)
        {
            return $@"Update [{dbName}].dbo.ghest
                    Set pard=pard+@amount
                    Where par_no=@stringTrackNumber";
        }
    }
}
