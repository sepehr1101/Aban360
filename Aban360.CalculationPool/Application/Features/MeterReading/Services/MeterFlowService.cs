using Aban360.CalculationPool.Application.Features.MeterReading.Handlers.Commands.Creata.Contracts;
using Aban360.CalculationPool.Application.Features.MeterReading.Handlers.Queries.Contracts;
using Aban360.CalculationPool.Domain.Constants;
using Aban360.CalculationPool.Domain.Features.MeterReading.Dtos.Commands;
using Aban360.CalculationPool.Domain.Features.MeterReading.Dtos.Queries;
using Aban360.CalculationPool.Persistence.Features.MeterReading.Commands.Implementations;
using Aban360.CalculationPool.Persistence.Features.MeterReading.Commands.Contracts;
using Aban360.CalculationPool.Persistence.Features.MeterReading.Queries.Contracts;
using Aban360.ClaimPool.Domain.Features.Land.Dto.Commands;
using Aban360.ClaimPool.Persistence.Features.Land.Commands.Implementations;
using Aban360.ClaimPool.Persistence.Features.Land.Queries.Contracts;
using Aban360.Common.BaseEntities;
using Aban360.Common.Db.Constants.Literals;
using Aban360.Common.Db.Dapper;
using Aban360.Common.Db.Services;
using Aban360.SystemPool.Application.Features.Settings.Services;
using Aban360.Common.Exceptions;
using Aban360.Common.Extensions;
using Aban360.Common.Enums;
using Aban360.Common.Literals;
using Aban360.OldCalcPool.Domain.Features.Db70.Dto.Queries;
using Aban360.OldCalcPool.Domain.Features.Processing.Dto.Commands;
using Aban360.OldCalcPool.Domain.Features.WaterReturn.Dto.Queries;
using Aban360.OldCalcPool.Persistence.Features.Db70.Queries.Contracts;
using Aban360.OldCalcPool.Persistence.Features.Processing.Commands.Implementations;
using Aban360.OldCalcPool.Persistence.Features.Processing.Queries.Contracts;
using Aban360.ReportPool.Domain.Base;
using DNTPersianUtils.Core;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Configuration;
using System.Data;
using System.Text.Json;
using Aban360.Common.Timing;
using Aban360.UserPool.Persistence.Features.Auth.Queries.Contracts;
using Aban360.UserPool.Domain.Features.Auth.Entities;
using Aban360.CalculationPool.Application.Features.MeterReading.Handlers.Commands.Creata.Implementations;
using Aban360.CalculationPool.Application.Features.MeterReading.Handlers.Queries.Implementations;
using Aban360.Common.ApplicationUser;
using Aban360.OldCalcPool.Application.Features.Processing.Handlers.Commands.Contracts;
using Aban360.OldCalcPool.Domain.Features.Processing.Dto.Queries.Input;
using Aban360.OldCalcPool.Domain.Features.Processing.Dto.Queries.Output;
using Aban360.CalculationPool.Application.Features.MeterReading.Services;

namespace Aban360.CalculationPool.Application.Features.MeterReading.Services
{
    public interface IMeterFlowService
    {
        Task<MeterReadingCheckedOutputDto> CalculationConfirmationAsync(int latestFlowId, Guid userId, CancellationToken cancellationToken);
        Task MeterFlowValidationGetAsync(int id, CancellationToken cancellationToken);
        Task MeterFlowValidationGetAsync(int id, MeterFlowStepEnum latestFlowId, CancellationToken cancellationToken);
        Task<MeterReadingCheckedOutputDto> ConsumptionCheckedAsync(int latestFlowId, IAppUser appUser, CancellationToken cancellationToken);
        Task<IEnumerable<MeterReadingDetailDataOutputDto>> InitialCalculationAsync(int latestFlowId, IAppUser appUser, CancellationToken cancellationToken);
        Task MeterReadingCalculationConfirmThenSendSmsAsync(int latestFlowId, Guid userId, CancellationToken cancellationToken);
    }

    internal sealed class MeterFlowService : AbstractBaseConnection, IMeterFlowService
    {
        private readonly IHttpContextAccessor _contextAccessor;
        private readonly IMeterReadingDetailQueryService _meterReadingDetailService;
        private readonly ICommonMemberQueryService _commonMemberQueryService;
        private readonly ICommonZoneService _commonZoneService;
        private readonly IMeterFlowQueryService _meterFlowQueryService;
        private readonly IBedBesQueryService _bedBesQueryService;
        private readonly IVariabService _variabService;
        private readonly ICounterStateQueryService _counterStateQueryService;
        private readonly IUserQueryService _userQueryService;
        private readonly IT51QueryService _t51QueryService;
        private readonly IT5QueryService _t5QueryService;
        private readonly IT7QueryService _t7QueryService;
        private readonly IT41QueryService _t41QueryService;
        private readonly IIdempotentOperationService _idempotentOperationService;
        static int[] _CalculationConfirmationinvalidCounterStateCode =
        {
            (int)CounterStateCodeEnum.Close,
            (int)CounterStateCodeEnum.Block,
            (int)CounterStateCodeEnum.NonRead
        };
        const int _CalculationConfirmationpaymentDeadline = 5;
        const int _CalculationConfirmationmaxPayIdLen = 13;
        const int _CalculationConfirmationtype = 1;
        const string _CalculationConfirmationtypeTitle = "قبض";
        const string _CalculationConfirmationreadingStateTitle = "دارای کد مامور";
        private readonly IOldTariffEngine _tariffEngine;
        private readonly IMeterReadingSmsService _detailSendSmsHandler;
        private readonly IBillIssuanceSettingsService _billIssuanceSettings;
        public MeterFlowService(IHttpContextAccessor contextAccessor, IMeterReadingDetailQueryService meterReadingDetailService, ICommonMemberQueryService commonMemberQueryService, ICommonZoneService commonZoneService, IMeterFlowQueryService meterFlowQueryService, IBedBesQueryService bedBesQueryService, IVariabService variabService, ICounterStateQueryService counterStateQueryService, IUserQueryService userQueryService, IT51QueryService t51QueryService, IT7QueryService t7QueryService, IT5QueryService t5QueryService, IT41QueryService t41QueryService, IIdempotentOperationService idempotentOperationService, IConfiguration configuration, IOldTariffEngine tariffEngine, IMeterReadingSmsService detailSendSmsHandler, IBillIssuanceSettingsService billIssuanceSettings) : base(configuration)
        {
            _billIssuanceSettings = billIssuanceSettings;
            _contextAccessor = contextAccessor;
            _contextAccessor.NotNull(nameof(contextAccessor));
            _meterReadingDetailService = meterReadingDetailService;
            _meterReadingDetailService.NotNull(nameof(meterReadingDetailService));
            _commonMemberQueryService = commonMemberQueryService;
            _commonMemberQueryService.NotNull(nameof(commonMemberQueryService));
            _commonZoneService = commonZoneService;
            _commonZoneService.NotNull(nameof(commonZoneService));
            _meterFlowQueryService = meterFlowQueryService;
            _meterFlowQueryService.NotNull(nameof(meterFlowQueryService));
            _bedBesQueryService = bedBesQueryService;
            _bedBesQueryService.NotNull(nameof(bedBesQueryService));
            _variabService = variabService;
            _variabService.NotNull(nameof(variabService));
            _counterStateQueryService = counterStateQueryService;
            _counterStateQueryService.NotNull(nameof(counterStateQueryService));
            _userQueryService = userQueryService;
            _userQueryService.NotNull(nameof(userQueryService));
            _t51QueryService = t51QueryService;
            _t51QueryService.NotNull(nameof(t51QueryService));
            _t5QueryService = t5QueryService;
            _t5QueryService.NotNull(nameof(t5QueryService));
            _t7QueryService = t7QueryService;
            _t7QueryService.NotNull(nameof(t7QueryService));
            _t41QueryService = t41QueryService;
            _t41QueryService.NotNull(nameof(t41QueryService));
            _idempotentOperationService = idempotentOperationService;
            _idempotentOperationService.NotNull(nameof(idempotentOperationService));
            _tariffEngine = tariffEngine;
            _tariffEngine.NotNull(nameof(tariffEngine));
            _detailSendSmsHandler = detailSendSmsHandler;
            _detailSendSmsHandler.NotNull(nameof(detailSendSmsHandler));
        }

        public async Task<MeterReadingCheckedOutputDto> CalculationConfirmationAsync(int latestFlowId, Guid userId, CancellationToken cancellationToken)
        {
            await _billIssuanceSettings.EnsureEnabledAsync(isBatch: true, cancellationToken);
            string operationKey = $"MeterFlowAmountConfirmed:{latestFlowId}";
            Guid lockToken = Guid.NewGuid();
            IdempotentOperationResultDto operation = await _idempotentOperationService.TryBegin(operationKey, lockToken);
            if (!operation.Acquired)
            {
                if (operation.Status == IdempotentOperationStatusEnum.Completed && !string.IsNullOrWhiteSpace(operation.ResponseJson))
                {
                    MeterReadingCheckedOutputDto? previousResult = JsonSerializer.Deserialize<MeterReadingCheckedOutputDto>(operation.ResponseJson);
                    if (previousResult is not null)
                    {
                        return previousResult;
                    }
                }

                throw new IdempotentOperationInProgressException("عملیات تایید مبلغ برای این جریان در حال انجام است.");
            }

            try
            {
                return await CalculationConfirmationExecute(latestFlowId, userId, operationKey, lockToken, cancellationToken);
            }
            catch
            {
                try
                {
                    await _idempotentOperationService.Fail(operationKey, lockToken);
                }
                catch
                {
                // Preserve the original business exception.
                }

                throw;
            }
        }

        private async Task<MeterReadingCheckedOutputDto> CalculationConfirmationExecute(int latestFlowId, Guid userId, string operationKey, Guid lockToken, CancellationToken cancellationToken)
        {
            await this.MeterFlowValidationGetAsync(latestFlowId, MeterFlowStepEnum.ConsumptionChecked, cancellationToken);
            var(meterReadings, firstFlowId) = await CalculationConfirmationGetMeterReadings(latestFlowId);
            int zoneId = meterReadings.FirstOrDefault().ZoneId;
            await _commonZoneService.IsUserInZone(userId, zoneId);
            ValidateConsumptionForConfirmation(meterReadings);
            IEnumerable<BedBesPreviousNumberAndDateOutputDto> previousBillsInfo = await CalculationConfirmationGetPreviousBills(meterReadings, zoneId);
            var(finalWarning, invalidMeterReadingsExcludedList) = await CalculationConfirmationGetDuplicateBills(meterReadings, previousBillsInfo, zoneId, userId);
            IEnumerable<MeterReadingDetailDataOutputDto> allMeterReadingWithoutInvalids = meterReadings.Where(r => !invalidMeterReadingsExcludedList.Any(invalid => invalid.Id == r.Id)).ToList();
            var(bedBesBatch, kasrHaBatch) = await CalculationConfirmationGetBedBesAndKasrHaDto(allMeterReadingWithoutInvalids, cancellationToken);
            ICollection<BillInsertDto> billsBatch = await CalculationConfirmationGetBillsInsertDto(bedBesBatch, kasrHaBatch);
            ICollection<MembersFazelabCountAndDebtAmountUpdateDto> memberDebtAmountBatch = bedBesBatch.Select(b => new MembersFazelabCountAndDebtAmountUpdateDto((int)b.Town, (int)b.Radif, b.ShGhabs1, _CalculationConfirmationinvalidCounterStateCode.Contains((int)b.CodVas) ? 0 : (long)b.Baha, b.TodayDate)).ToList();
            ICollection<ContorUpdateDto> contorsUpdateBatch = CalculationConfirmationGetContorsUpdateDto(bedBesBatch, previousBillsInfo);
            MeterFlowUpdateDto meterFlowUpdate = new(latestFlowId, userId, DateTime.Now);
            MeterFlowCreateDto newMeterFlow = await CalculationConfirmationGetMeterFlowCreate(latestFlowId, userId);
            string opLogText = string.Format(OpLogLiterals.GenerateBatchBillOpLog, billsBatch?.FirstOrDefault()?.ZoneTitle, bedBesBatch?.Count() ?? 0);
            User currentUser = await _userQueryService.Get(userId);
            return await CalculationConfirmationExceSql(bedBesBatch, kasrHaBatch, billsBatch, memberDebtAmountBatch, contorsUpdateBatch, meterFlowUpdate, newMeterFlow, currentUser, opLogText, operationKey, lockToken, finalWarning);
        }

        private async Task<MeterFlowCreateDto> CalculationConfirmationGetMeterFlowCreate(int latestFlowId, Guid userId)
        {
            MeterFlowGetDto meterFlow = await _meterFlowQueryService.Get(latestFlowId);
            return new MeterFlowCreateDto()
            {
                MeterFlowStepId = MeterFlowStepEnum.CalculationConfirmed,
                FirstFlowId = meterFlow.FirstFlowId,
                ZoneId = meterFlow.ZoneId,
                FileName = meterFlow.FileName,
                FromReadingNumber = meterFlow.FromReadingNumber,
                ToReadingNumber = meterFlow.ToReadingNumber,
                PrimaryCount = meterFlow.PrimaryCount,
                InsertByUserId = userId,
                InsertDateTime = DateTime.Now,
                Description = meterFlow.Description
            };
        }

        private async Task<(IEnumerable<MeterReadingDetailDataOutputDto>, int)> CalculationConfirmationGetMeterReadings(int latestFlowId)
        {
            int firstFlowId = await _meterFlowQueryService.GetFirstFlowId(latestFlowId);
            IEnumerable<MeterReadingDetailDataOutputDto> meterReadings = await _meterReadingDetailService.Get(firstFlowId, false);
            if (!meterReadings.Any())
            {
                throw new ReadingException(ExceptionLiterals.NotFoundMeterReadingDetail);
            }

            return (meterReadings, firstFlowId);
        }

        private async Task<(ICollection<BedBesCreateDto>, ICollection<KasrHaDto>)> CalculationConfirmationGetBedBesAndKasrHaDto(IEnumerable<MeterReadingDetailDataOutputDto> meterReadings, CancellationToken cancellationToken)
        {
            ICollection<BedBesCreateDto> bedBesBatch = new List<BedBesCreateDto>();
            ICollection<KasrHaDto> kasrHaBatch = new List<KasrHaDto>();
            string currnetDateJalali = DateTime.Now.ToShortPersianDateString();
            string month = currnetDateJalali.Substring(5, 2);
            foreach (var mr in meterReadings)
            {
                BedBesCreateDto bedBes = await CalculationConfirmationGetBedBes(mr, $"{CommonLiterals.WaterPayIdUniqueCode}{month}");
                bedBesBatch.Add(bedBes);
                if (mr.DiscountSum > 0)
                {
                    KasrHaDto kasrHa = CalculationConfirmationGerKasrHa(mr, bedBes);
                    kasrHaBatch.Add(kasrHa);
                }
            }

            if ((bedBesBatch?.Count() ?? 0) <= 0)
            {
                throw new ReadingException(ExceptionLiterals.NotFoundBillsToConfirm);
            }

            return (bedBesBatch, kasrHaBatch);
        }

        private async Task<MeterReadingCheckedOutputDto> CalculationConfirmationExceSql(ICollection<BedBesCreateDto> BedBesBatch, ICollection<KasrHaDto> kasrHaBatch, ICollection<BillInsertDto> billsBatch, ICollection<MembersFazelabCountAndDebtAmountUpdateDto> memberDebtAmountBatch, ICollection<ContorUpdateDto> contorsUpdateBatch, MeterFlowUpdateDto meterFlowUpdate, MeterFlowCreateDto newMeterFlow, User currentUser, string opLogText, string operationKey, Guid lockToken, string finalWarning)
        {
            string dbName = GetDbName(newMeterFlow.ZoneId);
            using (IDbConnection connection = _sqlReportConnection)
            {
                if (connection.State != ConnectionState.Open)
                {
                    connection.Open();
                }

                using (IDbTransaction transaction = connection.BeginTransaction(IsolationLevel.ReadUncommitted))
                {
                    BedBesCommandService bedBesCreateService = new(connection, transaction);
                    KasrHaCommandService kasrHaCommandService = new(connection, transaction);
                    MeterFlowCommandService meterFlowCommandService = new(connection, transaction);
                    BillCommandService billCommandService = new(connection, transaction);
                    MembersCommandService membersCommandService = new(connection, transaction);
                    ContorCommandService contorCommandService = new(connection, transaction);
                    WaterDebtCommandService waterDebtCommandService = new(connection, transaction);
                    OpLogWithTransactionCommandService opLogCommandService = new(_contextAccessor, connection, transaction);
                    await bedBesCreateService.InsertByBulk(BedBesBatch, dbName);
                    if ((kasrHaBatch?.Count() ?? 0) > 0)
                    {
                        await kasrHaCommandService.InsertByBulk(kasrHaBatch, dbName);
                    }

                    await billCommandService.InsertByBulk(billsBatch);
                    await membersCommandService.UpdateBedbes(memberDebtAmountBatch, dbName);
                    await contorCommandService.Update(contorsUpdateBatch, dbName, false);
                    await waterDebtCommandService.UpdateAmount(memberDebtAmountBatch);
                    await opLogCommandService.Insert(opLogText, currentUser);
                    await meterFlowCommandService.Update(meterFlowUpdate);
                    int newMeterFlowId = await meterFlowCommandService.Insert(newMeterFlow);
                    MeterReadingCheckedOutputDto result = CalculationConfirmationGetResult(newMeterFlowId, finalWarning);
                    await _idempotentOperationService.Complete(operationKey, lockToken, JsonSerializer.Serialize(result), connection, transaction);
                    transaction.Commit();
                    return result;
                }
            }
        }

        private async Task<(string, ICollection<MeterReadingDetailExcludedDto>)> CalculationConfirmationGetDuplicateBills(IEnumerable<MeterReadingDetailDataOutputDto> meterReadings, IEnumerable<BedBesPreviousNumberAndDateOutputDto> previousBillsInfo, int zoneId, Guid userId)
        {
            int firstFlowId = meterReadings?.FirstOrDefault()?.FlowImportedId ?? 0;
            var(invalidDuplicateReadingToExcludeList, invalidDuplicateCount, invalidLessThan5DayCount) = await CalculationConfirmationGetInvlaidDuplicateReading(meterReadings, previousBillsInfo, userId);
            await CalculationConfirmationExcludeExecSql(invalidDuplicateReadingToExcludeList, firstFlowId);
            string warningInvalidDuplicateMessage = invalidDuplicateCount == 0 ? string.Empty : ExceptionLiterals.InvalidDuplicateGenerateBill(invalidDuplicateCount);
            string warningInvalidLessThan5DayMessage = invalidLessThan5DayCount == 0 ? string.Empty : ExceptionLiterals.InvalidToleranceGenerateBill(invalidLessThan5DayCount);
            string finalWarning = $"{warningInvalidDuplicateMessage} - {warningInvalidLessThan5DayMessage}";
            return (finalWarning, invalidDuplicateReadingToExcludeList);
        }

        private async Task<(ICollection<MeterReadingDetailExcludedDto>, int, int)> CalculationConfirmationGetInvlaidDuplicateReading(IEnumerable<MeterReadingDetailDataOutputDto> meterReadings, IEnumerable<BedBesPreviousNumberAndDateOutputDto> previousBillsInfo, Guid userId)
        {
            ICollection<MeterReadingDetailExcludedDto> invalidDuplicateMeterReadingToExcludeList = new List<MeterReadingDetailExcludedDto>();
            DateTime currentDateTime = DateTime.Now;
            int invalidDuplicateCount = 0;
            int invalidLessThan5DayCount = 0;
            foreach (var item in meterReadings)
            {
                BedBesPreviousNumberAndDateOutputDto? previousBills = previousBillsInfo.Where(m => m.CustomerNumber == item.CustomerNumber).FirstOrDefault();
                if (previousBills is null)
                {
                    throw new ReadingException(ExceptionLiterals.InvalidPreviousBillInfo(item.BillId));
                }

                if (item.PreviousDateJalali.CompareTo(previousBills.PreviousDateJalali) != 0) //previousBills.PreviousDateJalali: تا تاریخ قرائت قبلی
                {
                    MeterReadingDetailExcludedDto excludeDto = new(item.Id, userId, currentDateTime, ExcludedCauseEnum.DuplicateBill, ReportLiterals.DuplicateBill);
                    invalidDuplicateMeterReadingToExcludeList.Add(excludeDto);
                    invalidDuplicateCount++;
                }
                else
                {
                    DateTime previousRegisterDate = ConvertDate.JalaliToDateTime(previousBills.RegisterDateJalali, true).Value;
                    if (item.DateBed.CompareTo(previousRegisterDate.AddDays(5).ToShortPersianDateString()) < 0) //تاریخ صدور قبض
                    {
                        MeterReadingDetailExcludedDto excludeDto = new(item.Id, userId, currentDateTime, ExcludedCauseEnum.DuplicateBill5, ReportLiterals.DuplicateBill5);
                        invalidDuplicateMeterReadingToExcludeList.Add(excludeDto);
                        invalidLessThan5DayCount++;
                    }
                }
            }

            return (invalidDuplicateMeterReadingToExcludeList, invalidDuplicateCount, invalidLessThan5DayCount);
        }

        private async Task<IEnumerable<BedBesPreviousNumberAndDateOutputDto>> CalculationConfirmationGetPreviousBills(IEnumerable<MeterReadingDetailDataOutputDto> meterReadings, int zoneId)
        {
            IEnumerable<BedBesPreviousNumberAndDateOutputDto> previousBillsInfo;
            using (IDbConnection connection = _sqlReportConnection)
            {
                if (connection.State != ConnectionState.Open)
                {
                    connection.Open();
                }

                using (IDbTransaction transaction = connection.BeginTransaction(IsolationLevel.ReadUncommitted))
                {
                    previousBillsInfo = await _bedBesQueryService.GetPreviousDateAndNumber(connection, transaction, zoneId, meterReadings.Select(m => m.CustomerNumber).ToList());
                }
            }

            return previousBillsInfo;
        }

        private async Task CalculationConfirmationExcludeExecSql(ICollection<MeterReadingDetailExcludedDto> invalidDupliateReading, int firstFlowId)
        {
            using (IDbConnection connection = _sqlReportConnection)
            {
                if (connection.State != ConnectionState.Open)
                {
                    connection.Open();
                }

                using (IDbTransaction transaction = connection.BeginTransaction(IsolationLevel.ReadUncommitted))
                {
                    MeterReadingDetailCommandService meterReadingDetailCommandService = new(connection, transaction);
                    await meterReadingDetailCommandService.Exclude(invalidDupliateReading, firstFlowId);
                    transaction.Commit();
                }
            }
        }

        private async Task<BedBesCreateDto> CalculationConfirmationGetBedBes(MeterReadingDetailDataOutputDto meterReading, string paymentIdOption)
        {
            MemberInfoGetDto memberInfo = await _commonMemberQueryService.Get(new ZoneIdAndCustomerNumber(meterReading.ZoneId, meterReading.CustomerNumber));
            var(sumItems, jam, pard) = TransactionIdGenerator.GetAmounts(memberInfo.DebtAmount ?? 0, meterReading.SumItems ?? 0);
            string currentDateJalali = DateTime.Now.ToShortPersianDateString();
            string mohlatDateJalali = DateTime.Now.AddDays(_CalculationConfirmationpaymentDeadline).ToShortPersianDateString();
            decimal barge = await _variabService.GetAndRenew(meterReading.ZoneId);
            string paymentId = jam < CommonLiterals.BedBesConditionPayableAmount ? string.Empty : TransactionIdGenerator.GeneratePaymentId((long)pard, meterReading.BillId, paymentIdOption);
            var s = new BedBesCreateDto()
            {
            };
            s.Town = meterReading.ZoneId;
            s.Radif = meterReading.CustomerNumber;
            s.Eshtrak = meterReading.ReadingNumber;
            s.Barge = barge;
            s.PriNo = meterReading.PreviousNumber;
            s.TodayNo = meterReading.CurrentNumber;
            s.PriDate = meterReading.PreviousDateJalali;
            s.TodayDate = meterReading.CurrentDateJalali;
            s.AbonFas = (decimal)meterReading.AbonFas;
            s.FasBaha = (decimal)meterReading.FasBaha;
            s.AbBaha = (decimal)meterReading.AbBaha;
            s.Ztadil = (decimal)meterReading.Ztadil;
            s.Masraf = (decimal)meterReading.Consumption;
            s.Shahrdari = (decimal)meterReading.Shahrdari;
            s.Modat = meterReading.Modat ?? 0;
            s.DateBed = currentDateJalali;
            s.JalaseNo = 0; //todo
            s.Mohlat = mohlatDateJalali;
            s.AbonAb = (decimal)meterReading.AbonAb;
            s.Baha = (decimal)sumItems;
            s.Pard = (decimal)pard;
            s.Jam = (decimal)jam;
            s.CodVas = meterReading.CurrentCounterStateCode;
            s.Ghabs = "1";
            s.Del = false;
            s.Type = "1";
            s.CodEnshab = meterReading.UsageId;
            s.Enshab = meterReading.MeterDiameterId;
            s.Elat = 0;
            s.Serial = 0;
            s.Ser = 0;
            s.ZaribFasl = meterReading.CurrentCounterStateCode is (int)CounterStateCodeEnum.Close or (int)CounterStateCodeEnum.Block
                ? 0
                : (decimal)meterReading.ZaribFasl;
            s.Ab10 = 0;
            s.Ab20 = 0;
            s.TedadVahd = meterReading.OtherUnit;
            s.TedKhane = meterReading.HouseholdNumber;
            s.TedadMas = meterReading.DomesticUnit;
            s.TedadTej = meterReading.CommercialUnit;
            s.NoeVa = meterReading.BranchTypeId;
            s.Jarime = 0;
            s.Masjar = 0;
            s.Sabt = 1;
            s.Rate = (decimal)meterReading.MonthlyConsumption;
            s.Operator = ReportLiterals.RayabOperator;
            s.Mamor = meterReading.AgentCode;
            s.TavizDate = meterReading.TavizDateJalali ?? string.Empty;
            s.ZaribCntr = 0;
            s.Zabresani = 0;
            s.ZaribD = (decimal)meterReading.ZaribD;
            s.Tafavot = 0;
            s.KasrHa = (decimal)meterReading.DiscountSum;
            s.FixMas = meterReading.ContractualCapacity;
            s.ShGhabs1 = meterReading.BillId;
            s.ShPard1 = paymentId.Length <= _CalculationConfirmationmaxPayIdLen ? paymentId : string.Empty;
            s.TabAbnA = 0;
            s.TabAbnF = 0;
            s.TabsFa = 0;
            s.NewAb = 0;
            s.NewFa = 0;
            s.Bodjeh = (decimal)meterReading.Bodjeh;
            s.Group1 = meterReading.ConsumptionUsageId;
            s.MasFas = (decimal)meterReading.Consumption;
            s.Faz = false;
            s.ChkKarbari = (decimal)meterReading.ChkKarbari;
            s.C200 = 0;
            s.DateIns = currentDateJalali;
            s.AbSevom = 0;
            s.AbSevom1 = 0;
            s.C70 = 0;
            s.C80 = 0;
            s.TmpDateBed = "";
            s.TmpPriDate = "";
            s.TmpTodayDate = "";
            s.TmpMohlat = "";
            s.TmpTavizDate = "";
            s.C90 = 0;
            s.C101 = 0;
            s.KhaliS = meterReading.EmptyUnit;
            s.EdarehK = meterReading.IsSpecial;
            s.Tafa402 = 0;
            s.Avarez = (decimal)meterReading.Avarez;
            s.TrackNumber = string.IsNullOrWhiteSpace(paymentId) ? 0 : long.Parse(paymentId); //Todo
            return s;
        }

        private KasrHaDto CalculationConfirmationGerKasrHa(MeterReadingDetailDataOutputDto meterReading, BedBesCreateDto bedBes)
        {
            KasrHaDto discount = new()
            {
                Town = meterReading.ZoneId,
                IdBedbes = 0,
                Radif = meterReading.CustomerNumber,
                CodEnshab = meterReading.UsageId,
                Barge = bedBes.Barge,
                PriDate = meterReading.PreviousDateJalali,
                TodayDate = meterReading.CurrentDateJalali,
                PriNo = meterReading.PreviousNumber,
                TodayNo = meterReading.CurrentNumber,
                Masraf = (decimal)meterReading.Consumption,
                AbBaha = (decimal)(meterReading?.AbBahaDiscount ?? 0),
                FasBaha = (decimal)(meterReading?.FazelabDiscount ?? 0) + (decimal)(meterReading?.HotSeasonFazelabDiscount ?? 0),
                AbonAb = (decimal)(meterReading?.AbonmanAbDiscount ?? 0),
                AbonFas = (decimal)(meterReading?.AbonmanFazelabDiscount ?? 0),
                TabAbnA = 0,
                TabAbnF = 0,
                Ab10 = 0,
                Shahrdari = (decimal)(meterReading?.MaliatDiscount ?? 0),
                Rate = (decimal)(meterReading?.MonthlyConsumption ?? 0),
                Baha = (decimal)(meterReading?.DiscountSum ?? 0),
                ShGhabs = meterReading.BillId,
                ShPard = bedBes.ShPard1,
                DateBed = bedBes.DateBed,
                TmpDateBed = "",
                TmpTodayDate = "",
                TedVahd = meterReading?.OtherUnit ?? 0,
                TedKhane = meterReading?.HouseholdNumber ?? 0,
                TedadMas = meterReading?.DomesticUnit ?? 0,
                TedadTej = meterReading?.CommercialUnit ?? 0,
                ZaribFasl = (decimal)meterReading.HotSeasonDiscount,
                NoeVa = meterReading?.BranchTypeId ?? 0,
                Bodjeh = (decimal)(meterReading?.BoodjeDiscount ?? 0),
                JavaniDiscount = (decimal)meterReading.JavaniDiscount,
                AvarezDiscount = (decimal)meterReading.AvarezDiscount,
            };

            decimal itemizedTotal = discount.AbBaha + discount.FasBaha + discount.AbonAb + discount.AbonFas
                + discount.Shahrdari + discount.ZaribFasl + discount.Bodjeh + discount.JavaniDiscount + discount.AvarezDiscount;
            if (itemizedTotal == discount.Baha)
            {
                return discount;
            }

            // قرائت‌های قدیمی ممکن است فقط جمع تخفیف معتبر داشته باشند.
            return discount with
            {
                AbBaha = 0,
                FasBaha = 0,
                AbonAb = 0,
                AbonFas = 0,
                Shahrdari = 0,
                ZaribFasl = 0,
                Bodjeh = 0,
                JavaniDiscount = 0,
                AvarezDiscount = 0,
            };
        }

        private async Task<ICollection<BillInsertDto>> CalculationConfirmationGetBillsInsertDto(ICollection<BedBesCreateDto> bedBes, ICollection<KasrHaDto> kasrHa)
        {
            DateTime currentDate = DateTime.Now;
            IEnumerable<NumericDictionary> meterDiameterIds = await _t5QueryService.Get();
            NumericDictionary zoneInfo = await _t51QueryService.Get((int)(bedBes?.FirstOrDefault()?.Town ?? 0), true);
            IEnumerable<NumericDictionary> branchTypeIds = await _t7QueryService.Get();
            IEnumerable<NumericDictionary> usageIds = await _t41QueryService.Get();
            IEnumerable<CounterStateCodeDto> counterStateCodes = await _counterStateQueryService.Get(); //todo: change Dto -> NumericDictionary
            ICollection<BillInsertDto> bills = new List<BillInsertDto>();
            Dictionary<(decimal Town, decimal Radif, decimal Barge), KasrHaDto> discountsByBill =
                kasrHa.ToDictionary(k => (k.Town, k.Radif, k.Barge));
            foreach (BedBesCreateDto b in bedBes)
            {
                MemberInfoGetDto memberInfo = await _commonMemberQueryService.Get(new ZoneIdAndCustomerNumber((int)b.Town, (int)b.Radif));
                discountsByBill.TryGetValue((b.Town, b.Radif, b.Barge), out KasrHaDto? discountInfo);
                bool isVillageId = (int)b.Town > 140000;
                BillInsertDto newBill = new()
                {
                    ZoneId = (int)b.Town,
                    ZoneTitle = zoneInfo.Title,
                    UsageId = b.CodEnshab,
                    CustomerNumber = b.Radif,
                    BillId = b.ShGhabs1,
                    ReadingNumber = b.Eshtrak,
                    PreviousNumber = (int)b.PriNo,
                    NextNumber = (int)b.TodayNo,
                    PreviousDay = b.PriDate,
                    NextDay = b.TodayDate,
                    RegisterDay = b.DateBed,
                    RegisterDayGregorian = currentDate,
                    CounterStateTitle = counterStateCodes.Where(x => x.Id == b.CodVas).FirstOrDefault()?.Title ?? string.Empty,
                    UsageId2 = b.Group1,
                    UsageTitle = usageIds.Where(x => x.Id == b.CodEnshab).FirstOrDefault()?.Title ?? string.Empty,
                    UsageTitle2 = usageIds.Where(x => x.Id == b.Group1).FirstOrDefault()?.Title ?? string.Empty,
                    BranchType = branchTypeIds.Where(x => x.Id == b.NoeVa).FirstOrDefault()?.Title ?? string.Empty,
                    WaterDiameterId = b.Enshab,
                    WaterDiameterTitle = meterDiameterIds.Where(x => x.Id == b.Enshab).FirstOrDefault()?.Title ?? string.Empty,
                    Siphon100 = memberInfo.Siphon100,
                    Siphon125 = memberInfo.Siphon125,
                    Siphon150 = memberInfo.Siphon150,
                    Siphon200 = memberInfo.Siphon200,
                    Siphon5 = memberInfo.Siphon5,
                    Siphon6 = memberInfo.Siphon6,
                    Siphon7 = memberInfo.Siphon7,
                    Siphon8 = memberInfo.Siphon8,
                    ContractCapacity = b.FixMas,
                    DomesticCount = b.TedadMas,
                    CommercialCount = b.TedadTej,
                    OtherCount = b.TedadVahd,
                    EmptyCount = b.KhaliS,
                    HouseholdCount = (int)b.TedKhane,
                    Consumption = (int)b.Masraf,
                    Duration = (int)b.Modat,
                    ConsumptionAverage = (float)b.Rate,
                    Deadline = b.Mohlat,
                    Item1 = (long)b.AbBaha,
                    Item2 = (long)b.FasBaha,
                    Item3 = (long)b.AbonAb,
                    Item4 = (long)b.AbonFas,
                    Item5 = (long)b.Shahrdari,
                    Item6 = 0,
                    Item7 = 0,
                    Item8 = (long)b.Jarime,
                    Item9 = (long)b.Zabresani,
                    Item10 = (long)b.ZaribD,
                    Item11 = (long)b.ZaribFasl,
                    Item12 = (long)b.Ztadil,
                    Item13 = 0,
                    Item14 = 0,
                    Item15 = 0,
                    Item16 = (long)b.Bodjeh,
                    Item17 = 0,
                    Item18 = (long)b.Avarez,
                    SumItems = (long)b.Baha,
                    Payable = (long)b.Pard,
                    PreDebt = memberInfo.DebtAmount ?? 0,
                    TypeId = _CalculationConfirmationtypeTitle,
                    ItemOff1 = (long)(discountInfo?.AbBaha ?? 0),
                    ItemOff2 = (long)(discountInfo?.FasBaha ?? 0),
                    ItemOff3 = (long)(discountInfo?.AbonAb ?? 0),
                    ItemOff4 = (long)(discountInfo?.AbonFas ?? 0),
                    ItemOff5 = (long)(discountInfo?.Shahrdari ?? 0),
                    ItemOff6 = 0,
                    ItemOff7 = 0,
                    ItemOff8 = 0,
                    ItemOff9 = 0,
                    ItemOff10 = (long)(discountInfo?.JavaniDiscount ?? 0),
                    ItemOff11 = (long)(discountInfo?.ZaribFasl ?? 0),
                    ItemOff12 = 0,
                    ItemOff13 = 0,
                    ItemOff14 = 0,
                    ItemOff15 = 0,
                    ItemOff16 = (long)(discountInfo?.Bodjeh ?? 0),
                    ItemOff17 = 0,
                    ItemOff18 = (long)(discountInfo?.AvarezDiscount ?? 0),
                    IsFree = false,
                    VillageId = isVillageId ? b.Town.ToString() : string.Empty,
                    VillageName = isVillageId ? zoneInfo.Title : string.Empty,
                    ZoneId2 = b.Town.ToString(),
                    ReadingStateTitle = _CalculationConfirmationreadingStateTitle,
                    PayId = b.ShPard1,
                    CounterStateCode = (int)b.CodVas,
                    TypeCode = _CalculationConfirmationtype,
                    TypeTitle = _CalculationConfirmationtypeTitle,
                    ReturnCauseId = null,
                    ReturnCauseTitle = null,
                    BranchTypeId = (int)b.NoeVa,
                    IsSettlement = false,
                };
                bills.Add(newBill);
            }

            return bills;
        }

        private ICollection<ContorUpdateDto> CalculationConfirmationGetContorsUpdateDto(ICollection<BedBesCreateDto> bedBesInfo, IEnumerable<BedBesPreviousNumberAndDateOutputDto> previousBillsInfo)
        {
            return bedBesInfo.Select(b =>
            {
                BedBesPreviousNumberAndDateOutputDto? priInfo = previousBillsInfo.Where(p => p.CustomerNumber == b.Radif).FirstOrDefault();
                ContorUpdateDto contorDto;
                if (priInfo is null)
                {
                    throw new InvalidBillCommandException(ExceptionLiterals.InvalidPreviousBillsDataToGenerateContro(b.ShGhabs1));
                }
                else
                {
                    contorDto = new()
                    {
                        ZoneId = (int)b.Town,
                        CustomerNumber = (int)b.Radif,
                        //منظور از CurrentDateJalali, CurrentNumber تاریخ و رقم آخرین قرائت است.
                        //بهتر است درآینده این 2 فیلد به PreviousDateJalali,PreviousNumber تغیر کنند.
                        CurrentDateJalali = IsInvalidCounterStateCode((int)b.CodVas) ? priInfo.PreviousDateJalali : b.TodayDate,
                        CurrentNumber = IsInvalidCounterStateCode((int)b.CodVas) ? priInfo.PreviousNumber : (int)b.TodayNo,
                        Consumption = IsInvalidCounterStateCode((int)b.CodVas) ? priInfo.Consumption : (int)b.Masraf,
                        ConsumptionAverage = IsInvalidCounterStateCode((int)b.CodVas) ? priInfo.ConsumptionAverage : (float)b.Rate,
                        PreviousCounterState = (int)b.CodVas, //این فیلد به OldVas نگاشت خواهد شد.
                    };
                    return contorDto;
                }
            }).ToList();
            bool IsInvalidCounterStateCode(int curretnCounterStateCode) => _CalculationConfirmationinvalidCounterStateCode.Contains(curretnCounterStateCode);
        }

        private MeterReadingCheckedOutputDto CalculationConfirmationGetResult(int flowId, string finalMessage)
        {
            return new MeterReadingCheckedOutputDto(flowId, MeterFlowStepEnum.ClientNotification, string.Join(" . ", MessageLiterals.SuccessfullOperation, finalMessage));
        }

        public async Task MeterFlowValidationGetAsync(int id, CancellationToken cancellationToken)
        {
            MeterFlowValidationDto? meterFlowData = await _meterFlowQueryService.GetMeterFlowValidation(id);
            if (meterFlowData is not null && ((meterFlowData.RemovedDateTime is not null) || (meterFlowData.RemovedDateTime is null && meterFlowData.MeterFlowStepId == MeterFlowStepEnum.CalculationConfirmed)))
            {
                string insertDateJalali = ConvertDate.GregorianToJalali(meterFlowData.InsertDateTime);
                throw new ReadingException(ExceptionLiterals.InvalidDuplicateStepFlow(insertDateJalali));
            }
        }

        public async Task MeterFlowValidationGetAsync(int id, MeterFlowStepEnum latestFlowId, CancellationToken cancellationToken)
        {
            MeterFlowValidationDto? meterFlowData = await _meterFlowQueryService.GetMeterFlowValidation(id);
            if (meterFlowData is not null && ((meterFlowData.RemovedDateTime is not null) || (meterFlowData.RemovedDateTime is null && meterFlowData.MeterFlowStepId == MeterFlowStepEnum.CalculationConfirmed)))
            {
                string insertDateJalali = ConvertDate.GregorianToJalali(meterFlowData.InsertDateTime);
                throw new ReadingException(ExceptionLiterals.InvalidDuplicateStepFlow(insertDateJalali));
            }

            if (meterFlowData.MeterFlowStepId != latestFlowId)
            {
                throw new ReadingException(ExceptionLiterals.NonAccessStepFlow);
            }
        }

        public async Task<MeterReadingCheckedOutputDto> ConsumptionCheckedAsync(int latestFlowId, IAppUser appUser, CancellationToken cancellationToken)
        {
            await this.MeterFlowValidationGetAsync(latestFlowId, MeterFlowStepEnum.Calculated, cancellationToken);
            MeterFlowGetDto meterflow = await _meterFlowQueryService.Get(latestFlowId); //todo: Latest check
            IEnumerable<MeterReadingDetailDataOutputDto> meterReadings = await _meterReadingDetailService.Get(meterflow.FirstFlowId, false);
            ValidateConsumptionForConfirmation(meterReadings);
            MeterFlowUpdateDto meterFlowUpdate = new(latestFlowId, appUser.UserId, DateTime.Now);
            MeterFlowCreateDto newMeterFlow = new()
            {
                MeterFlowStepId = MeterFlowStepEnum.ConsumptionChecked,
                FirstFlowId = meterflow.FirstFlowId,
                ZoneId = meterflow.ZoneId,
                FileName = meterflow.FileName,
                FromReadingNumber = meterflow.FromReadingNumber,
                ToReadingNumber = meterflow.ToReadingNumber,
                PrimaryCount = meterflow.PrimaryCount,
                InsertByUserId = appUser.UserId,
                InsertDateTime = DateTime.Now,
                Description = meterflow.Description
            };
            string opLogText = string.Format(OpLogLiterals.MeterReadingFileConsumptionCheckOpLog, meterflow.FirstFlowId, meterflow.FileName);
            int newMeterFlowId = await ConsumptionCheckedExecSql(meterFlowUpdate, newMeterFlow, latestFlowId, appUser, opLogText);
            return new MeterReadingCheckedOutputDto(newMeterFlowId, MeterFlowStepEnum.CalculationConfirmed, MessageLiterals.SuccessfullOperation);
        }

        private static void ValidateConsumptionForConfirmation(IEnumerable<MeterReadingDetailDataOutputDto> meterReadings)
        {
            int invalidCount = 0;
            const int billIdLimit = 5;
            List<string> invalidBillIds = new(billIdLimit);
            foreach (MeterReadingDetailDataOutputDto reading in meterReadings)
            {
                if (reading.ExcludedByUserId is not null || reading.RemovedByUserId is not null)
                {
                    continue;
                }

                bool invalid = reading.CurrentNumber < 0 || reading.PreviousNumber < 0 ||
                    reading.Consumption < 0 || reading.MonthlyConsumption < 0 ||
                    (reading.CurrentCounterStateCode == (int)CounterStateCodeEnum.WithoutConsumption && reading.CurrentNumber != reading.PreviousNumber) ||
                    (reading.CurrentCounterStateCode == (int)CounterStateCodeEnum.Common && reading.CurrentNumber < reading.PreviousNumber);

                if (invalid)
                {
                    invalidCount++;
                    if (invalidBillIds.Count < billIdLimit)
                    {
                        invalidBillIds.Add(string.IsNullOrWhiteSpace(reading.BillId) ? "فاقد شناسه قبض" : reading.BillId);
                    }
                }
            }

            if (invalidCount > 0)
            {
                string billIdLabel = invalidCount > billIdLimit ? "شناسه قبض ۵ مورد اول" : "شناسه قبض موارد نامعتبر";
                string billIds = string.Join("، ", invalidBillIds);
                throw new ReadingException($"امکان تأیید لیست وجود ندارد. تعداد {invalidCount} رکورد قرائت دارای مصرف منفی یا ناسازگاری ارقام کنتور است. لطفاً آن‌ها را اصلاح کنید یا از لیست خارج نمایید. {billIdLabel}: {billIds}");
            }
        }

        private async Task<int> ConsumptionCheckedExecSql(MeterFlowUpdateDto meterFlowUpdate, MeterFlowCreateDto newMeterFlow, int latestFlowId, IAppUser appUser, string opLogText)
        {
            using (IDbConnection connection = _sqlReportConnection)
            {
                if (connection.State != ConnectionState.Open)
                {
                    connection.Open();
                }

                using (IDbTransaction transaction = connection.BeginTransaction(IsolationLevel.ReadUncommitted))
                {
                    MeterFlowCommandService meterFlowCommandService = new(connection, transaction);
                    OpLogWithTransactionCommandService opLogCommandService = new(_contextAccessor, connection, transaction);
                    await meterFlowCommandService.Update(meterFlowUpdate);
                    int newMeterFlowId = await meterFlowCommandService.Insert(newMeterFlow);
                    await opLogCommandService.Insert(opLogText, appUser);
                    transaction.Commit();
                    return newMeterFlowId;
                }
            }
        }

        public async Task<IEnumerable<MeterReadingDetailDataOutputDto>> InitialCalculationAsync(int latestFlowId, IAppUser appUser, CancellationToken cancellationToken)
        {
            await this.MeterFlowValidationGetAsync(latestFlowId, cancellationToken);
            //todo: use cancellationToken
            int firstFlowId = await _meterFlowQueryService.GetFirstFlowId(latestFlowId);
            IEnumerable<MeterReadingDetailDataOutputDto> readingDetails = await _meterReadingDetailService.Get(firstFlowId, false);
            ICollection<MeterReadingWithAbBahaResultUpdateDto> consumptionsInfo = new List<MeterReadingWithAbBahaResultUpdateDto>();
            foreach (var readingDetail in readingDetails)
            {
                if (InitialCalculationCounterStateValidation(readingDetail.CurrentCounterStateCode, readingDetail.CurrentNumber, readingDetail.PreviousNumber))
                {
                    MeterImaginaryInputDto meterImaginary = InitialCalculationGetMeterImaginary(readingDetail);
                    AbBahaCalculationDetails abBahaCalc = await _tariffEngine.Handle(meterImaginary, cancellationToken);
                    consumptionsInfo.Add(InitialCalculationGetMeterReadingDetail(readingDetail, abBahaCalc));
                    readingDetail.SumItems = abBahaCalc.SumItems;
                    readingDetail.SumItemsBeforeDiscount = abBahaCalc.SumItemsBeforeDiscount;
                    readingDetail.DiscountSum = abBahaCalc.DiscountSum;
                    readingDetail.Consumption = abBahaCalc.Consumption;
                    readingDetail.MonthlyConsumption = abBahaCalc.MonthlyConsumption;
                //remove duplicate code
                }
                else
                {
                    MeterReadingWithAbBahaResultUpdateDto zeroValue = new(readingDetail.Id, 0, 0, 0, 0, 0);
                    consumptionsInfo.Add(zeroValue);
                    readingDetail.SumItems = 0;
                    readingDetail.SumItemsBeforeDiscount = 0;
                    readingDetail.DiscountSum = 0;
                    readingDetail.Consumption = 0;
                    readingDetail.MonthlyConsumption = 0;
                }
            }

            await InitialCalculationCommandTransactions(consumptionsInfo, latestFlowId, appUser);
            return readingDetails;
        }

        private async Task InitialCalculationCommandTransactions(ICollection<MeterReadingWithAbBahaResultUpdateDto> consumptionsInfo, int latestFlowId, IAppUser appUser)
        {
            using (IDbConnection connection = _sqlReportConnection)
            {
                if (connection.State != ConnectionState.Open)
                {
                    connection.Open();
                }

                using (IDbTransaction transaction = connection.BeginTransaction(IsolationLevel.ReadUncommitted))
                {
                    MeterReadingDetailCommandService meterReadingDetailCommandService = new(connection, transaction);
                    MeterFlowCommandService meterFlowCommandService = new(connection, transaction);
                    await meterReadingDetailCommandService.Update(consumptionsInfo);
                    MeterFlowUpdateDto meterFlowUpdate = new(latestFlowId, appUser.UserId, DateTime.Now);
                    await meterFlowCommandService.Update(meterFlowUpdate);
                    MeterFlowGetDto meterFlow = await _meterFlowQueryService.Get(latestFlowId);
                    MeterFlowCreateDto newMeterFlow = new()
                    {
                        MeterFlowStepId = MeterFlowStepEnum.Calculated,
                        FirstFlowId = meterFlow.FirstFlowId,
                        ZoneId = meterFlow.ZoneId,
                        FileName = meterFlow.FileName,
                        FromReadingNumber = meterFlow.FromReadingNumber,
                        ToReadingNumber = meterFlow.ToReadingNumber,
                        PrimaryCount = meterFlow.PrimaryCount,
                        InsertByUserId = appUser.UserId,
                        InsertDateTime = DateTime.Now,
                    };
                    await meterFlowCommandService.Insert(newMeterFlow);
                    transaction.Commit();
                }
            }
        }

        //private async Task CreateCalculatedFlow(int latestFlowId, IAppUser appUser)
        //{
        //    MeterFlowUpdateDto meterFlowUpdate = new(latestFlowId, appUser.UserId, DateTime.Now);
        //    _meterFlowQueryService.Update(meterFlowUpdate);
        //    MeterFlowGetDto meterFlow = await _meterFlowQueryService.Get(latestFlowId);
        //    MeterFlowCreateDto newMeterFlow = new()
        //    {
        //        MeterFlowStepId = MeterFlowStepEnum.Calculated,
        //        ZoneId = meterFlow.ZoneId,
        //        FileName = meterFlow.FileName,
        //        InsertByUserId = appUser.UserId,
        //        InsertDateTime = DateTime.Now,
        //    };
        //    await _meterFlowQueryService.Create(newMeterFlow);
        //}
        private MeterImaginaryInputDto InitialCalculationGetMeterImaginary(MeterReadingDetailDataOutputDto readingDetail)
        {
            CustomerDetailInfoInputDto customerInfo = new()
            {
                ZoneId = readingDetail.ZoneId,
                Radif = readingDetail.CustomerNumber,
                BranchType = readingDetail.BranchTypeId, //todo
                UsageId = readingDetail.UsageId,
                DomesticUnit = readingDetail.DomesticUnit,
                CommertialUnit = readingDetail.CommercialUnit,
                OtherUnit = readingDetail.OtherUnit,
                EmptyUnit = readingDetail.EmptyUnit,
                WaterInstallationDateJalali = readingDetail.WaterInstallationDateJalali,
                SewageInstallationDateJalali = readingDetail.SewageInstallationDateJalali,
                WaterRegisterDate = readingDetail.WaterRegisterDate,
                SewageRegisterDate = readingDetail.SewageRegisterDate,
                SewageCalcState = readingDetail.SewageCalcState,
                ContractualCapacity = readingDetail.ContractualCapacity,
                HouseholdDate = readingDetail.HouseholdDate,
                HouseholdNumber = readingDetail.HouseholdNumber,
                ReadingNumber = readingDetail.ReadingNumber,
                VillageId = readingDetail.VillageId,
                IsSpecial = readingDetail.IsSpecial,
                VirtualCategoryId = readingDetail.VirtualCategoryId,
                CounterStateCode = readingDetail.CurrentCounterStateCode,
            };
            MeterInfoByPreviousDataInputDto meterInfo = new()
            {
                BillId = readingDetail.BillId,
                PreviousDateJalali = readingDetail.PreviousDateJalali,
                PreviousNumber = readingDetail.PreviousNumber,
                CurrentDateJalali = readingDetail.CurrentDateJalali,
                CurrentMeterNumber = readingDetail.CurrentNumber,
                CounterStateCode = readingDetail.CurrentCounterStateCode
            };
            return new MeterImaginaryInputDto()
            {
                CustomerInfo = customerInfo,
                MeterPreviousData = meterInfo,
            };
        }

        private MeterReadingWithAbBahaResultUpdateDto InitialCalculationGetMeterReadingDetail(MeterReadingDetailDataOutputDto readingDetail, AbBahaCalculationDetails abBahaCalc)
        {
            return new MeterReadingWithAbBahaResultUpdateDto(readingDetail.Id, abBahaCalc.SumItems, abBahaCalc.SumItemsBeforeDiscount, abBahaCalc.DiscountSum, abBahaCalc.Consumption, abBahaCalc.MonthlyConsumption)
            {
                AbBahaDiscount = (decimal)abBahaCalc.AbBahaDiscount,
                HotSeasonDiscount = (decimal)abBahaCalc.HotSeasonDiscount,
                HotSeasonFazelabDiscount = (decimal)abBahaCalc.HotSeasonFazelabDiscount,
                FazelabDiscount = (decimal)abBahaCalc.FazelabDiscount,
                AbonmanAbDiscount = (decimal)abBahaCalc.AbonmanAbDiscount,
                AbonmanFazelabDiscount = (decimal)abBahaCalc.AbonmanFazelabDiscount,
                AvarezDiscount = (decimal)abBahaCalc.AvarezDiscount,
                JavaniDiscount = (decimal)abBahaCalc.JavaniDiscount,
                BoodjeDiscount = (decimal)abBahaCalc.BoodjeDiscount,
                MaliatDiscount = (decimal)abBahaCalc.MaliatDiscount,
            };
        }

        private bool InitialCalculationCounterStateValidation(int counterStateCode, int currentNumber, int previousNumber)
        {
            if (currentNumber < 0 || previousNumber < 0)
                return false;

            int[] invalidCounterStateCode = new int[]
            {
                4,
                6,
                7,
                8,
                9,
                10
            };
            if (invalidCounterStateCode.Contains(counterStateCode))
            {
                return false;
            }
            else if ((counterStateCode == 3 || counterStateCode == 5) && currentNumber > previousNumber)
            {
                return false;
            }

            return true;
        }

        public async Task MeterReadingCalculationConfirmThenSendSmsAsync(int latestFlowId, Guid userId, CancellationToken cancellationToken)
        {
            MeterReadingCheckedOutputDto calculationConfirmResult = await this.CalculationConfirmationAsync(latestFlowId, userId, cancellationToken);
            await _detailSendSmsHandler.MeterReadingDetailSendSmsAsync(latestFlowId, userId, cancellationToken);
        }
    }
}
