using Aban360.ReportPool.Application.Features.Base.Validations;
using Aban360.Common.Literals;
using Aban360.ReportPool.Domain.Features.BuiltIns.ServiceLinkTransaction.Inputs;
using FluentValidation;

namespace Aban360.ReportPool.Application.Features.BuiltsIns.ServiceLinkTransactions.Validations
{
    public class PrepaymentAndCalculationValidator : BaseValidator<PrepaymentAndCalculationInputDto>
    {
        public PrepaymentAndCalculationValidator()
        {

            RuleFor(prepayment => prepayment.Input)
             .NotEmpty().WithMessage(ExceptionLiterals.NotNull)
             .NotNull().WithMessage(ExceptionLiterals.NotNull);
        }

    }
}
