using System.Reflection;
using Aban360.ClaimPool.Application.Features.Request.Services;
using Aban360.Common.Exceptions;
using Xunit;

public sealed class BillIdAssignmentTests
{
    private static readonly MethodInfo FormatMethod = typeof(IRequestFinalizationService).Assembly
        .GetType("Aban360.ClaimPool.Application.Features.Request.Services.RequestFinalizationService", true)!
        .GetMethod("SetBillIdGetCustomerNumber", BindingFlags.NonPublic | BindingFlags.Static)!;

    [Theory]
    [InlineData(1200, 131401, 1200)]
    [InlineData(123456, 131301, 11234560)]
    [InlineData(123456, 131305, 51234560)]
    [InlineData(9500000, 140101, 95000002)]
    public void FormatsRawCounterDeterministically(int raw, int zone, int expected)
    {
        Assert.Equal(expected, Format(raw, zone));
        Assert.Equal(expected, Format(raw, zone));
    }

    [Theory]
    [InlineData(0, 131401)]
    [InlineData(-1, 131401)]
    [InlineData(9499999, 140101)]
    [InlineData(10000000, 140101)]
    [InlineData(1000000, 131301)]
    [InlineData(100000000, 131401)]
    public void RejectsInvalidRawOrFinalRadif(int raw, int zone)
    {
        TargetInvocationException error = Assert.Throws<TargetInvocationException>(() => Format(raw, zone));
        Assert.IsType<InvalidTrackingException>(error.InnerException);
    }

    private static int Format(int raw, int zone) => (int)FormatMethod.Invoke(null, new object[] { raw, zone })!;
}
