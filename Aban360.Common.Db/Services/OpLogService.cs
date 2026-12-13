using Aban360.Common.ApplicationUser;
using Aban360.Common.Categories.UseragentLog;
using Aban360.Common.Db.Dapper;
using Aban360.Common.Exceptions;
using Aban360.Common.Extensions;
using Aban360.Common.Literals;
using Aban360.Common.Timing;
using Dapper;
using DNTPersianUtils.Core;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Configuration;
using System.Data;
using System.Text.Json;

namespace Aban360.Common.Db.Services
{
    public sealed class OpLogWithTransactionCommandService
    {
        private readonly IHttpContextAccessor _contextAccessor;
        private readonly IDbConnection _connection;
        private readonly IDbTransaction _transaction;
        public OpLogWithTransactionCommandService(
            IHttpContextAccessor contextAccessor,
            IDbConnection connection,
            IDbTransaction transaction)
        {
            _contextAccessor = contextAccessor;
            _contextAccessor.NotNull(nameof(contextAccessor));

            _connection = connection;
            _connection.NotNull(nameof(connection));

            _transaction = transaction;
            _transaction.NotNull(nameof(transaction));
        }

        public async Task Insert(string text, IAppUser appUser)
        {
            LogInfo logInfo = DeviceDetection.GetLogInfo(_contextAccessor.HttpContext.Request);
            OpLogInsertDto insertDto = new()
            {
                UserId = appUser.UserId,
                DisplayName = appUser.FullName,
                UserName = appUser.Username,
                Ip = _contextAccessor.HttpContext.Connection.RemoteIpAddress.MapToIPv4().ToString(),
                SystemInfo = JsonSerializer.Serialize(logInfo),
                Description = text,
                Scope = string.Empty,
            };

            string command = GetInsertCommand();
            int recordEffected = await _connection.ExecuteAsync(command, insertDto, _transaction);
            if (recordEffected <= 0)
            {
                throw new InvalidDateException(ExceptionLiterals.InvalidInsertOpLog);
            }
        }
        public async Task Insert(string text, IOperationLogUser user)
        {
            LogInfo logInfo = DeviceDetection.GetLogInfo(_contextAccessor.HttpContext.Request);
            OpLogInsertDto insertDto = new()
            {
                UserId = user.Id    ,
                DisplayName = user.FullName,
                UserName = user.Username,
                Ip = _contextAccessor.HttpContext.Connection.RemoteIpAddress.MapToIPv4().ToString(),
                SystemInfo = JsonSerializer.Serialize(logInfo),
                Description = text,
                Scope = string.Empty,
            };

            string command = GetInsertCommand();
            int recordEffected = await _connection.ExecuteAsync(command, insertDto, _transaction);
            if (recordEffected <= 0)
            {
                throw new InvalidDateException(ExceptionLiterals.InvalidInsertOpLog);
            }
        }
        private string GetInsertCommand()
        {
            return $@"Insert CustomerWarehouse.dbo.OpLog(
                        UserId,DisplayName,UserName,
                        Ip,SystemInfo,RegisterDateTime,Description,Scope)
                    Values(
                        @UserId ,@DisplayName ,@UserName ,
                        @Ip ,@SystemInfo ,@RegisterDateTime ,@Description ,@Scope)";
        }
    }
    public interface IOpLogCommandService
    {
        Task Insert(string text, IAppUser appUser);
    }
    internal sealed class OpLogCommandService : AbstractBaseConnection,IOpLogCommandService
    {
        private readonly IHttpContextAccessor _contextAccessor;
        public OpLogCommandService(
            IHttpContextAccessor contextAccessor,
            IConfiguration configuration)
                : base(configuration)
        {
            _contextAccessor = contextAccessor;
            _contextAccessor.NotNull(nameof(contextAccessor));
        }

        public async Task Insert(string text, IAppUser appUser)
        {
            LogInfo logInfo = DeviceDetection.GetLogInfo(_contextAccessor.HttpContext.Request);
            OpLogInsertDto insertDto = new()
            {
                UserId = appUser.UserId,
                DisplayName = appUser.FullName,
                UserName = appUser.Username,
                Ip = _contextAccessor.HttpContext.Connection.RemoteIpAddress.MapToIPv4().ToString(),
                SystemInfo = JsonSerializer.Serialize(logInfo),
                Description = text,
                Scope = string.Empty,
            };

            string command = GetInsertCommand();
            using Microsoft.Data.SqlClient.SqlConnection connection = _sqlReportConnection;
            int recordEffected = await connection.ExecuteAsync(command, insertDto);
            if (recordEffected <= 0)
            {
                throw new InvalidDateException(ExceptionLiterals.InvalidInsertOpLog);
            }
        }
        private string GetInsertCommand()
        {
            return $@"Insert CustomerWarehouse.dbo.OpLog(
                        UserId,DisplayName,UserName,
                        Ip,SystemInfo,RegisterDateTime,Description,Scope)
                    Values(
                        @UserId ,@DisplayName ,@UserName ,
                        @Ip ,@SystemInfo ,@RegisterDateTime ,@Description ,@Scope)";
        }
    }
    public interface IOpLogQueryService
    {
        Task<IEnumerable<OpLogDataDto>> Get(OpLogGetDto input);
    }
    public sealed class OpLogQueryService : AbstractBaseConnection, IOpLogQueryService
    {
        public OpLogQueryService(IConfiguration configuration)
            : base(configuration)
        {
        }
        public async Task<IEnumerable<OpLogDataDto>> Get(OpLogGetDto input)
        {
            if (input is null)
                throw new CustomValidationException("اطلاعات جست‌وجوی لاگ عملیات ارسال نشده است.");
            string query = GetFromToDateQuery();
            DateTime fromDate = PersianDateTimeParser.Parse(input.FromDateJalali, "00:00", "تاریخ شروع");
            DateTime toDate = PersianDateTimeParser.Parse(input.ToDateJalali, "00:00", "تاریخ پایان");
            if (fromDate > toDate)
                throw new InvalidDateException("تاریخ شروع نباید بعد از تاریخ پایان باشد.");
            if (toDate == DateTime.MaxValue.Date)
                throw new InvalidDateException("تاریخ پایان خارج از محدودهٔ پشتیبانی‌شدهٔ گزارش است.");
            var toDateExclusive = toDate.AddDays(1);
            using var connection = _sqlReportConnection;
            IEnumerable<OpLogDataDto> datas = await connection.QueryAsync<OpLogDataDto>(query, new { fromDate, toDateExclusive });
            datas.ForEach(d => d.RegisterDateJalali = d.RegisterDateTime.ToShortPersianDateString());

            return datas;
        }
        private string GetFromToDateQuery()
        {
            return @"Select Top 10000
                    	Id,
                    	UserId,
                    	DisplayName,
                    	UserName,
                    	Ip,
                    	SystemInfo,
                    	RegisterDateTime,
                    	Description,
                        Scope
                    From CustomerWarehouse.dbo.OpLog
                    Where 
                    RegisterDateTime >= @fromDate AND RegisterDateTime < @toDateExclusive
                    ORDER BY RegisterDateTime DESC, Id DESC";
        }
    }
    public record OpLogInsertDto
    {
        public Guid UserId { get; set; }
        public string DisplayName { get; set; }
        public string UserName { get; set; }
        public string Ip { get; set; }
        public string SystemInfo { get; set; }
        public DateTime RegisterDateTime { get; set; } = DateTime.Now;
        public string Description { get; set; }
        public string? Scope { get; set; }
    }
    public record OpLogDataDto
    {
        public int Id { get; set; }
        public Guid UserId { get; set; }
        public string DisplayName { get; set; }
        public string UserName { get; set; }
        public string Ip { get; set; }
        public string SystemInfo { get; set; }
        public DateTime RegisterDateTime { get; set; }
        public string? RegisterDateTimeJalali => RegisterDateTime < new System.Globalization.PersianCalendar().MinSupportedDateTime
            ? null : RegisterDateTime.ToString("yyyy/MM/dd HH:mm:ss", System.Globalization.CultureInfo.GetCultureInfo("fa-IR"));
        public string RegisterDateJalali { get; set; }
        public string Description { get; set; }
        public string? Scope { get; set; }
    }
    public record OpLogGetDto
    {
        public string FromDateJalali { get; set; }
        public string ToDateJalali { get; set; }
    }
}
