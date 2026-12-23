using Aban360.ClaimPool.Application.Features.Request.Handler.Commands.Create.Contracts;
using Aban360.ClaimPool.Domain.Constants;
using Aban360.ClaimPool.Domain.Features.Request.Dto.Commands;
using Aban360.ClaimPool.Domain.Features.Request.Dto.Queries;
using Aban360.ClaimPool.Persistence.Features.Request.Commands.Implementations;
using Aban360.ClaimPool.Persistence.Features.Request.Queries.Contracts;
using Aban360.ClaimPool.Persistence.Features.Request.Queries.Implementations;
using Aban360.Common.BaseEntities;
using Aban360.Common.Db.Dapper;
using Aban360.Common.Exceptions;
using Aban360.Common.Extensions;
using Aban360.Common.Literals;
using Aban360.OldCalcPool.Persistence.Features.Processing.Queries.Contracts;
using Aban360.ReportPool.Domain.Base;
using DNTPersianUtils.Core;
using FluentValidation;
using FluentValidation.Results;
using Microsoft.Extensions.Configuration;
using System.Data;

namespace Aban360.ClaimPool.Application.Features.Request.Handler.Commands.Create.Implementations
{
    internal sealed class SetInstallmentRequestHandler : AbstractBaseConnection, ISetInstallmentRequestHandler
    {
        private readonly ITrackingQueryService _trackingQueryService;
        private readonly IMoshtrakQueryService _moshtrakQueryService;
        private readonly IKartQueryService _kartQueryService;
        private readonly IVariabService _variabService;
        private readonly IValidator<InstallmentRequestInputDto> _validator;
        private const int MaxMonthlyInterval = 3;
        private const int MaxInstallmentCount = 9;
        private const int PrePaymentType = 0;
        private const int InstallmentType = 1;
        private const int RoundingUnit = 1000;
        private static readonly int _operator = ReportLiterals.RayabOperator;
        static string _title = "تقسیط";
        static string _insertBy = ReportLiterals.RayabPersian;
        public SetInstallmentRequestHandler(
            ITrackingQueryService trackingQueryService,
            IMoshtrakQueryService moshtrakQueryService,
            IKartQueryService kartQueryService,
            IVariabService variabService,
            IValidator<InstallmentRequestInputDto> validator,
            IConfiguration configuration)
                : base(configuration)
        {
            _trackingQueryService = trackingQueryService;
            _trackingQueryService.NotNull(nameof(trackingQueryService));

            _moshtrakQueryService = moshtrakQueryService;
            _moshtrakQueryService.NotNull(nameof(moshtrakQueryService));

            _kartQueryService = kartQueryService;
            _kartQueryService.NotNull(nameof(kartQueryService));

            _variabService = variabService;
            _variabService.NotNull(nameof(variabService));

            _validator = validator;
            _validator.NotNull(nameof(validator));
        }

        public async Task<ReportOutput<InstallmentRequestHeaderOutputDto, InstallmentRequestDataOutputDto>> Handle(InstallmentRequestInputDto inputDto, CancellationToken cancellationToken)
        {
            await ValidateInputAsync(inputDto, cancellationToken);
            TrackingOutputDto trackingInfo = await _trackingQueryService.GetLatest(inputDto.TrackNumber);
            ValidateRequest(trackingInfo.StatusId, inputDto);
            MoshtrakOutputDto moshtrakInfo = (await _moshtrakQueryService.Get(new MoshtrakGetDto(trackingInfo.ZoneId, null, null, inputDto.TrackNumber), MoshtrakSearchTypeEnum.ByTrackNumber)).FirstOrDefault();
            IEnumerable<KartGetDto> kartInfo = await _kartQueryService.GetAll(trackingInfo.StringTrackNumber, trackingInfo.ZoneId);
            if (string.IsNullOrWhiteSpace(trackingInfo.BillId))
            {
                throw new InvalidBillIdException(ExceptionLiterals.InvalidBillId);
            }

            ReportOutput<InstallmentRequestHeaderOutputDto, InstallmentRequestDataOutputDto> result = CreateReport(inputDto, kartInfo, trackingInfo, moshtrakInfo);
            List<GhestInsertDto> ghests = await CreateGhestRowsAsync(result.ReportData.ToList(), trackingInfo, moshtrakInfo);
            MoshtrakInstallmentUpdateDto moshtrakUpdate = new(trackingInfo.TrackNumber, inputDto.PrepaymentPercent, inputDto.InstallmentCount);
            KartInstallmentUpdateDto kartUpdate = CreateKartUpdate(inputDto, moshtrakInfo, ghests);
            await PersistInstallmentsAsync(ghests, moshtrakUpdate, kartUpdate, trackingInfo);

            return result;
        }

        private static KartInstallmentUpdateDto CreateKartUpdate(InstallmentRequestInputDto inputDto, MoshtrakOutputDto moshtrakInfo, List<GhestInsertDto> ghests)
        {
            return new KartInstallmentUpdateDto()
            {
                ZoneId = moshtrakInfo.ZoneId,
                StringTrackNumber = moshtrakInfo.StringTrackNumber,
                FirstInstallment = ghests.FirstOrDefault(g => g.InstallmentNumber == 0)?.Cod3 ?? 0,
                InstallmentPercent = inputDto.PrepaymentPercent,
                InstallmentCount = inputDto.InstallmentCount,
                Installment = ghests.FirstOrDefault(g => g.InstallmentNumber != 0)?.Cod3 ?? 0,
                InsertedBy = _insertBy,
                Operator = _operator
            };
        }

        private async Task PersistInstallmentsAsync(List<GhestInsertDto> ghests, MoshtrakInstallmentUpdateDto moshtrakUpdate, KartInstallmentUpdateDto kartUpdate, TrackingOutputDto trackingInfo)
        {
            string dbName = GetDbName(trackingInfo.ZoneId);
            using (IDbConnection connection = _sqlReportConnection)
            {
                if (connection.State != ConnectionState.Open)
                    connection.Open();
                using (IDbTransaction transaction = connection.BeginTransaction(IsolationLevel.Serializable))
                {
                    TrackingCommandService trackingCommandService = new(connection, transaction);
                    await trackingCommandService.EnsureLatestAsync(trackingInfo);
                    GhestCommandService ghestCommandService = new(connection, transaction);
                    KartCommandService kartCommandService = new(connection, transaction);
                    MoshtrakCommandService moshtrakCommandService = new(connection, transaction);

                    long payable = await kartCommandService.GetRequestPayableAsync(trackingInfo, dbName);
                    long installmentTotal = ghests.Sum(row => row.Payable);
                    if (payable != installmentTotal)
                        throw new InvalidTrackingException(ExceptionLiterals.InstallmentTotalMismatch(installmentTotal, payable));
                    await ghestCommandService.RemoveRequestRowsAsync(trackingInfo.StringTrackNumber, trackingInfo.ZoneId, dbName);
                    await ghestCommandService.Insert(ghests, dbName);
                    await moshtrakCommandService.Update(moshtrakUpdate, dbName);
                    await kartCommandService.Update(kartUpdate, dbName);

                    transaction.Commit();
                }
            }
        }
        private static void ValidateRequest(int statusId, InstallmentRequestInputDto inputDto)
        {
            TrackingStatusEnum status = (TrackingStatusEnum)statusId;
            if (status is not (TrackingStatusEnum.CalculationConfirmed or TrackingStatusEnum.AmountIsConfirmed))
            {
                throw new InvalidTrackingException(ExceptionLiterals.InvalidStatusId);
            }
            if (inputDto.MonthlyDuration > MaxMonthlyInterval)
            {
                throw new InvalidTrackingException(ExceptionLiterals.InvalidMonthlyDuration(MaxMonthlyInterval));
            }
            if (inputDto.InstallmentCount > MaxInstallmentCount)
            {
                throw new InvalidTrackingException(ExceptionLiterals.InvalidFewInstallmentCount(MaxInstallmentCount));
            }
            if (inputDto.InstallmentCount == 0 && inputDto.PrepaymentPercent != 100)
            {
                throw new InvalidTrackingException(ExceptionLiterals.InvalidInstallmentCount);
            }
        }

        private static (long Prepayment, long EachInstallment, long Remainder) CalculateInstallmentAmounts(InstallmentRequestInputDto inputDto, long payable)
        {
            long firstInstallment = (long)(payable * (inputDto.PrepaymentPercent / 100.0));
            long roundedPrepayment = RoundToThousands(firstInstallment);
            if (inputDto.InstallmentCount == 0 && inputDto.PrepaymentPercent == 100)
            {
                return (roundedPrepayment, 0, 0);
            }

            long amountAfterPrepayment = payable - roundedPrepayment;
            long eachInstallment = RoundToThousands(amountAfterPrepayment / inputDto.InstallmentCount);
            long remainder = amountAfterPrepayment - eachInstallment * inputDto.InstallmentCount;

            return (roundedPrepayment, eachInstallment, remainder);
        }

        private static long RoundToThousands(long amount) => amount / RoundingUnit * RoundingUnit;

        private static List<InstallmentRequestDataOutputDto> CreateSchedule(InstallmentRequestInputDto inputDto, IEnumerable<KartGetDto> kartInfo, string billId, string currentDateJalali)
        {
            string[] dueDatesJalali = CalculateDueDates(currentDateJalali, inputDto.InstallmentCount + 1, inputDto.MonthlyDuration);
            // jam_ha stores the final payable for each item, including adjusted refunds.
            long payable = kartInfo?.Sum(row => row.Sum) ?? 0;

            if (inputDto.PrepaymentPercent == 100)
            {
                return [CreatePayment(payable, billId, dueDatesJalali[0], 0)];
            }
            return CreateSplitPayments(inputDto, billId, dueDatesJalali, payable);
        }
        private static ReportOutput<InstallmentRequestHeaderOutputDto, InstallmentRequestDataOutputDto> CreateReport(InstallmentRequestInputDto inputDto, IEnumerable<KartGetDto> kartInfo, TrackingOutputDto trackingInfo, MoshtrakOutputDto moshtrakInfo)
        {
            List<InstallmentRequestDataOutputDto> data = CreateSchedule(inputDto, kartInfo, trackingInfo.BillId, DateTime.Now.ToShortPersianDateString());
            InstallmentRequestHeaderOutputDto header = new()
            {
                Amount = data.Sum(x => x.Amount),
                InstallmentCount = inputDto.InstallmentCount,
                PrePaymentAmount = data.FirstOrDefault()?.Amount ?? 0,
                PrePaymentPercent = inputDto.PrepaymentPercent,
                InstallmentAmount = data.Count > 1 ? data[1].Amount : 0,
                TrackNumber = trackingInfo.TrackNumber,
                ServiceGroupTitle = trackingInfo.ServiceGroupTitle,
                BillId = trackingInfo.BillId,
                RegionTitle = trackingInfo.RegionTitle,
                ZoneTitle = trackingInfo.ZoneTitle,
                FullName = $"{moshtrakInfo?.FirstName ?? string.Empty} {moshtrakInfo?.Surname ?? string.Empty}",
                RecordCount = data.Count,
                Title = _title,
            };
            return new ReportOutput<InstallmentRequestHeaderOutputDto, InstallmentRequestDataOutputDto>(_title, header, data);
        }
        private static List<InstallmentRequestDataOutputDto> CreateSplitPayments(InstallmentRequestInputDto inputDto, string billId, string[] dueDatesJalali, long payable)
        {
            (long prepayment, long eachInstallment, long remainder) = CalculateInstallmentAmounts(inputDto, payable);
            // Apply the rounding remainder before generating the prepayment ID.
            List<InstallmentRequestDataOutputDto> data = [CreatePayment(prepayment + remainder, billId, dueDatesJalali[0], 0)];
            for (int i = 1; i <= inputDto.InstallmentCount; i++)
            {
                data.Add(CreatePayment(eachInstallment, billId, dueDatesJalali[i], i));
            }

            return data;
        }
        private static InstallmentRequestDataOutputDto CreatePayment(long amount, string billId, string dueDateJalali, int number)
        {
            string paymentId = TransactionIdGenerator.GeneratePaymentId(amount, billId, $"{CommonLiterals.BranchPayIdUniqueCode}0{number}");
            return new InstallmentRequestDataOutputDto(amount, dueDateJalali, paymentId, number);
        }
        private async Task ValidateInputAsync(InstallmentRequestInputDto inputDto, CancellationToken cancellationToken)
        {
            ValidationResult validationResult = await _validator.ValidateAsync(inputDto, cancellationToken);
            if (!validationResult.IsValid)
            {
                string message = string.Join(", ", validationResult.Errors.Select(x => x.ErrorMessage));
                throw new CustomValidationException(message);
            }
        }
        private async Task<List<GhestInsertDto>> CreateGhestRowsAsync(List<InstallmentRequestDataOutputDto> data, TrackingOutputDto trackingInfo, MoshtrakOutputDto moshtrakInfo)
        {
            decimal[] barges = await _variabService.GetAndRenew(trackingInfo.ZoneId, data.Count);
            List<GhestInsertDto> ghests = new();
            for (int counter = 0; counter < data.Count; counter++)
            {
                InstallmentRequestDataOutputDto payment = data[counter];
                GhestInsertDto ghest = new()
                {
                    ZoneId = trackingInfo.ZoneId,
                    CustomerNumber = moshtrakInfo.CustomerNumber,
                    StringTrackNumber = trackingInfo.StringTrackNumber,
                    Identify = 0,
                    Cod1 = 0,
                    Cod2 = 0,
                    Cod3 = payment.Amount,
                    Barge = barges[counter],
                    Payable = payment.Amount,
                    Type = counter == 0 ? PrePaymentType : InstallmentType,
                    InstallmentNumber = counter,
                    CurrentDateJalali = DateTime.Now.ToShortPersianDateString(),
                    DueDateJalali = payment.DueDateJalali,
                    InsertBy = _insertBy,
                    BillId = trackingInfo.BillId ?? string.Empty,
                    PaymentId = payment.PaymentId,
                };
                ghests.Add(ghest);
            }

            return ghests;
        }
        private static string[] CalculateDueDates(string dateJalali, int installmentCount, int monthlyDuration)
        {
            string[] dateJalaliItems = dateJalali.Split('/');
            short day = Convert.ToInt16(dateJalaliItems[2]);

            // From day 26 onward, the first payment is due on day 5 of the next month.
            if (day > 25)
            {
                int nextMonth = Convert.ToInt32(dateJalaliItems[1]) + 1;
                if (nextMonth > 12)
                {
                    nextMonth = 1;
                    dateJalaliItems[0] = (Convert.ToInt32(dateJalaliItems[0]) + 1).ToString();
                }

                dateJalaliItems[1] = nextMonth.ToString("00");
            }

            string formalDay = day > 25 || day <= 5 ? "05" : day <= 15 ? "15" : "25";
            string firstDateJalali = $@"{dateJalaliItems[0]}/{dateJalaliItems[1]}/{formalDay}";

            string[] dueDatesJalali = new string[installmentCount];
            dueDatesJalali[0] = firstDateJalali;
            int month = Convert.ToInt32(dateJalaliItems[1]);
            for (int i = 1; i < installmentCount; i++)
            {
                month = month + monthlyDuration;
                if (month > 12)
                {
                    month = month - 12;
                    dateJalaliItems[0] = (Convert.ToInt32(dateJalaliItems[0]) + 1).ToString();
                }

                string formalMonth = month.ToString();
                if (formalMonth.Length != 2)
                {
                    formalMonth = $@"0{month.ToString()}";
                }
                string date = $@"{dateJalaliItems[0]}/{formalMonth}/{formalDay}";
                dueDatesJalali[i] = date;
            }
            return dueDatesJalali;
        }
    }
}
