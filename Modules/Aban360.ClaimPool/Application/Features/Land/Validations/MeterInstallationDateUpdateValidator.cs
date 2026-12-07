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
        }

        private static bool IsValidInstallationDate(string? value) =>
            string.IsNullOrWhiteSpace(value) ||
            (value.Length == 10 && value[4] == '/' && value[7] == '/' &&
             value.Where((_, index) => index is not (4 or 7)).All(char.IsAsciiDigit) &&
             value.ToGregorianDateOnly().HasValue);
    }
}
