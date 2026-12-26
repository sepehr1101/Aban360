using System.Reflection;
using Aban360.ClaimPool.Application.Features.Request.Services;
using Aban360.ClaimPool.Domain.Features.Request.Dto.Commands;
using Xunit;

public class RequestEditSiphonTests
{
    [Theory]
    [InlineData(1, 100)]
    [InlineData(2, 125)]
    [InlineData(3, 150)]
    [InlineData(4, 200)]
    [InlineData(0, 0)]
    [InlineData(5, 5)]
    [InlineData(8, 8)]
    public void EditStoresDiameterAndPreservesItOnNextEdit(int value, int expected)
    {
        Type type = typeof(IRequestLifecycleService).Assembly.GetType(
            "Aban360.ClaimPool.Application.Features.Request.Services.RequestLifecycleService")!;
        ConstructorInfo constructor = Assert.Single(type.GetConstructors());
        object[] dependencies = constructor.GetParameters().Select(parameter =>
            BillingQueryStub.For(parameter.ParameterType, (method, _) =>
                method.Name == "GetServicesSelected" ? new MoshtrakServiceDto()
                    : throw new InvalidOperationException(method.Name))).ToArray();
        object service = constructor.Invoke(dependencies);
        MethodInfo map = type.GetMethod("MoshtrakRequestUpdateGetUpdateDto", BindingFlags.Instance | BindingFlags.NonPublic)!;
        MoshtrakUpdateInputDto input = new() { MainSiphon = value, Siphon100 = 2 };
        MoshtrakUpdateInfoDto first = (MoshtrakUpdateInfoDto)map.Invoke(service, [input])!;
        Assert.Equal(expected, first.MainSiphon);
        Assert.Equal(2, first.Siphon100);
        MoshtrakUpdateInfoDto second = (MoshtrakUpdateInfoDto)map.Invoke(service, [input with { MainSiphon = first.MainSiphon }])!;
        Assert.Equal(expected, second.MainSiphon);
    }
}
