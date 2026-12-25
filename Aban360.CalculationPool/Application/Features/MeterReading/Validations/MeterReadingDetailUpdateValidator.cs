using Aban360.CalculationPool.Application.Features.Base;
using Aban360.CalculationPool.Domain.Features.MeterReading.Dtos.Commands;
using Aban360.Common.Literals;
using FluentValidation;

namespace Aban360.CalculationPool.Application.Features.MeterReading.Validations
{
    public class MeterReadingDetailUpdateValidator : BaseValidator<MeterReadingDetailUpdateDto>
    {
        public MeterReadingDetailUpdateValidator()
        {
            RuleFor(m=>m.Id)
               .NotNull().WithMessage(ExceptionLiterals.NotNull)
               .NotEmpty().WithMessage(ExceptionLiterals.NotNull);

            //RuleFor(m => m.CurrentCounterStateCode)
            //   .NotNull().WithMessage(ExceptionLiterals.NotNull) ;

            RuleFor(m => m.CurrentNumber)
                .GreaterThanOrEqualTo(0).WithMessage(ExceptionLiterals.InvalidNegativeMeterNumber);

            //RuleFor(m=>m.CurrentDateJalali)
            //   .NotNull().WithMessage(ExceptionLiterals.NotNull)
            //   .NotEmpty().WithMessage(ExceptionLiterals.NotNull);
        }
    }
}
