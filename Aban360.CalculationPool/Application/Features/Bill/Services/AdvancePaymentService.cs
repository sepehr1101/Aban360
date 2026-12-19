using System.Globalization;
using Aban360.CalculationPool.Domain.Features.Bill.Dtos.Queries;
using Aban360.Common.ApplicationUser;
using Aban360.Common.BaseEntities;
using Aban360.Common.Db.Constants.Literals;
using Aban360.Common.Db.Services;
using Aban360.Common.Exceptions;
using Aban360.Common.Extensions;
using Aban360.Common.Literals;
using DNTPersianUtils.Core;

namespace Aban360.CalculationPool.Application.Features.Bill.Services;

public interface IAdvancePaymentService
{
    Task<AdvancePaymentOutputDto> GetAsync(AdvancePaymentInputDto input, IAppUser appUser, CancellationToken cancellationToken);
}

internal sealed class AdvancePaymentService(
    IPaymentIdsService paymentIdsService,
    ICommonMemberQueryService memberQueryService,
    ICommonZoneService zoneService,
    IOpLogCommandService opLogCommandService) : IAdvancePaymentService
{
    // The existing payment ID encodes thousands of rials in at most eight digits.
    private const long MaxAmount = 99_999_999_000;

    public async Task<AdvancePaymentOutputDto> GetAsync(AdvancePaymentInputDto input, IAppUser appUser, CancellationToken cancellationToken)
    {
        string? billId = input.BillId?.Trim();
        if (billId is null || !TransactionIdGenerator.IsBillIdStructureValid(billId))
            throw new InvalidBillIdException(ExceptionLiterals.InvalidBillId);

        if (input.Amount <= 0 || input.Amount > MaxAmount || input.Amount % 1000 != 0)
            throw new CustomValidationException("مبلغ علی الحساب باید مثبت، مضرب ۱۰۰۰ ریال و حداکثر ۹۹٬۹۹۹٬۹۹۹٬۰۰۰ ریال باشد.");

        cancellationToken.ThrowIfCancellationRequested();
        string paymentId = await paymentIdsService.GeneratePaymentIdGetAsync(new GeneratePaymentIdInputDto
        {
            BillId = billId,
            Amount = input.Amount,
            IsWater = true
        }, appUser, cancellationToken);

        ZoneIdAndCustomerNumber? customer = await memberQueryService.Get(billId);
        if (customer is null || customer.ZoneId <= 0)
            throw new InvalidBillIdException(ExceptionLiterals.InvalidBillId);

        // Check the zone of the customer details independently of the payment-ID lookup.
        await zoneService.IsUserInZone(appUser, customer.ZoneId);
        MemberInfoGetDto? member = await memberQueryService.Get(customer);
        if (member is null || member.ZoneId != customer.ZoneId || !string.Equals(member.BillId?.Trim(), billId, StringComparison.Ordinal))
            throw new InvalidBillIdException(ExceptionLiterals.InvalidBillId);

        DateTime now = DateTime.Now;
        string firstName = member.FirstName?.Trim() ?? string.Empty;
        string surname = member.Surname?.Trim() ?? string.Empty;
        AdvancePaymentOutputDto result = new()
        {
            BillId = billId,
            PaymentId = paymentId,
            Amount = input.Amount,
            FirstName = firstName,
            Surname = surname,
            FullName = $"{firstName} {surname}".Trim(),
            DateJalali = now.ToShortPersianDateString(),
            Time = now.ToString("HH:mm:ss", CultureInfo.InvariantCulture),
            RegionTitle = member.RegionTitle?.Trim() ?? string.Empty,
            ZoneTitle = member.ZoneTitle?.Trim() ?? string.Empty
        };

        string opLogText = string.Format(CultureInfo.InvariantCulture, OpLogLiterals.AdvancePaymentRequestOpLog, result.BillId, result.Amount, result.PaymentId);
        await opLogCommandService.Insert(opLogText, appUser);
        return result;
    }
}
