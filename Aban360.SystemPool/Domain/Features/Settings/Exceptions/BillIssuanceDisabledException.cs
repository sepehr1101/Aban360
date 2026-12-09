using Aban360.Common.Exceptions;

namespace Aban360.SystemPool.Domain.Features.Settings.Exceptions;

public sealed class BillIssuanceDisabledException(string message) : CustomValidationException(message)
{
}
