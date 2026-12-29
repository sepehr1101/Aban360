using Aban360.ClaimPool.Application.Features.Base.Validations;
using Aban360.ClaimPool.Domain.Features.Land.Dto.Commands;
using Aban360.Common.Literals;
using FluentValidation;
using DNTPersianUtils.Core;

namespace Aban360.ClaimPool.Application.Features.Land.Validations
{
    public class MeterInstallationDateUpdateValidator : BaseValidator<MeterInstallationUpdateInputDto>
    {
        public MeterInstallationDateUpdateValidator()
        {
            RuleFor(f => f.Id)
                .NotEmpty().WithMessage(ExceptionLiterals.NotNull)
                .NotNull().WithMessage(ExceptionLiterals.NotNull);

            RuleFor(f => f.ZoneId)
                .NotEmpty().WithMessage(ExceptionLiterals.NotNull)
                .NotNull().WithMessage(ExceptionLiterals.NotNull);

            RuleFor(f => f.CustomerNumber)
                .NotEmpty().WithMessage(ExceptionLiterals.NotNull)
                .NotNull().WithMessage(ExceptionLiterals.NotNull);

            RuleFor(f => f.BillId)
                .NotEmpty().WithMessage(ExceptionLiterals.NotNull)
                .NotNull().WithMessage(ExceptionLiterals.NotNull);

            RuleFor(f => f.MeterInstallationDateJalali)
                .Must(IsValidInstallationDate).WithMessage(ExceptionLiterals.InvalidDate);

            RuleFor(f => f.SiphonInstallationDateJalali)
                .Must(IsValidInstallationDate).WithMessage(ExceptionLiterals.InvalidDate);

            RuleFor(f => f.MeterRequestDateJalali)
                .Must(IsValidRequestDate).WithMessage(ExceptionLiterals.InvalidDate)
                .Must((input, requestDate) => IsRequestNotAfterInstallation(requestDate, input.MeterInstallationDateJalali))
                .WithMessage("تاریخ واگذاری آب نباید بعد از تاریخ نصب آب باشد.");

            RuleFor(f => f.SiphonRequestDateJalali)
                .Must(value => value == string.Empty || IsValidRequestDate(value)).WithMessage(ExceptionLiterals.InvalidDate)
                .Must((input, requestDate) => requestDate != string.Empty ||
                    string.IsNullOrWhiteSpace(input.SiphonInstallationDateJalali) ||
                    input.SiphonInstallationDateJalali == "1330/01/01")
                .WithMessage("ثبت یا نگهداری تاریخ نصب فاضلاب بدون تاریخ واگذاری فاضلاب مجاز نیست.")
                .Must((input, requestDate) => IsRequestNotAfterInstallation(requestDate, input.SiphonInstallationDateJalali))
                .WithMessage("تاریخ واگذاری فاضلاب نباید بعد از تاریخ نصب فاضلاب باشد.");
        }

        private static bool IsValidRequestDate(string? value) =>
            value is null || (!string.IsNullOrWhiteSpace(value) && IsValidInstallationDate(value));

        private static bool IsRequestNotAfterInstallation(string? requestDate, string? installationDate) =>
            requestDate is null || string.IsNullOrWhiteSpace(installationDate) ||
            !IsValidRequestDate(requestDate) || !IsValidInstallationDate(installationDate) ||
            installationDate == "1330/01/01" ||
            string.CompareOrdinal(requestDate, installationDate) <= 0;

        private static bool IsValidInstallationDate(string? value) =>
            string.IsNullOrWhiteSpace(value) ||
            (value.Length == 10 && value[4] == '/' && value[7] == '/' &&
             value.Where((_, index) => index is not (4 or 7)).All(char.IsAsciiDigit) &&
             value.ToGregorianDateOnly().HasValue);
    }
}
