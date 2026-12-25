using System.Reflection;
using Aban360.ClaimPool.Application.Features.Request.Handler.Commands.Create.Contracts;
using Aban360.ClaimPool.Application.Features.Request.Handler.Commands.Create.Implementations;
using Aban360.ClaimPool.Application.Features.Request.Validations;
using Aban360.ClaimPool.Domain.Features.Request.Dto.Commands;
using Aban360.ClaimPool.Domain.Features.Request.Dto.Queries;
using Aban360.Common.Extensions;
using FluentValidation;
using Microsoft.Extensions.Configuration;
using Xunit;

public sealed class AssessmentSewageMappingTests
{
    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    public void AssessmentMapsIndependentSewageValuesIncludingExplicitZero(int group)
    {
        AssessmentResultInputDto input = JsonOperation.Unmarshal<AssessmentResultInputDto>(
            "{\"domesticUnit\":5,\"commertialUnit\":6,\"otherUnit\":7,\"contractualCapacity\":8,\"mainSiphon\":125,\"sewageDomesticUnit\":2,\"sewageCommercialUnit\":0,\"sewageOtherUnit\":3,\"sewageContractualCapacity\":4}");
        input.ServiceGroupId = group;
        MoshtrkUpdateDto output = Map(input, ExistingData());
        Assert.Equal(5, output.DomesticUnit);
        Assert.Equal(8, output.ContractualCapacity);
        Assert.Equal(125, output.MainSiphon);
        Assert.Equal(2, output.SewageDomesticUnit);
        Assert.Equal(0, output.SewageCommercialUnit);
        Assert.Equal(3, output.SewageOtherUnit);
        Assert.Equal(4, output.SewageContractualCapacity);
    }

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    public void MissingSewageFieldsRetainSavedValuesAndNeverCopyWater(int group)
    {
        AssessmentResultInputDto input = new() { ServiceGroupId = group, MainSiphon = 125, DomesticUnit = 5, CommertialUnit = 6, OtherUnit = 7, ContractualCapacity = 8 };
        MoshtrkUpdateDto output = Map(input, ExistingData());
        Assert.Equal(9, output.SewageDomesticUnit);
        Assert.Equal(10, output.SewageCommercialUnit);
        Assert.Equal(11, output.SewageOtherUnit);
        Assert.Equal(12, output.SewageContractualCapacity);
        MoshtrkUpdateDto empty = Map(input, new MoshtrakOutputDto());
        Assert.Equal(0, empty.SewageDomesticUnit);
        Assert.Equal(0, empty.SewageContractualCapacity);
    }

    private static MoshtrakOutputDto ExistingData() => new() { SewageDomesticUnit = 9, SewageCommercialUnit = 10, SewageOtherUnit = 11, SewageContractualCapacity = 12 };

    private static MoshtrkUpdateDto Map(AssessmentResultInputDto input, MoshtrakOutputDto existing)
    {
        Type type = typeof(ISetAssessmentResultHandler).Assembly.GetType("Aban360.ClaimPool.Application.Features.Request.Handler.Commands.Create.Implementations.SetAssessmentResultHandler", true)!;
        ConstructorInfo constructor = type.GetConstructors().Single();
        object[] args = constructor.GetParameters().Select(parameter =>
        {
            if (parameter.ParameterType == typeof(IConfiguration)) return (object)new ConfigurationBuilder().Build();
            if (parameter.ParameterType == typeof(IValidator<AssessmentResultInputDto>)) return (object)new AssessmentResultValidator();
            AfterSaleQueryProxy proxy = (AfterSaleQueryProxy)DispatchProxy.Create(parameter.ParameterType, typeof(AfterSaleQueryProxy));
            proxy.Call = (_, _) => parameter.ParameterType == typeof(IMoshtrakService)
                ? new MoshtrakServiceDto { s0 = 1, s1 = 1 }
                : throw new InvalidOperationException("Unexpected assessment query");
            return proxy;
        }).ToArray();
        object handler = constructor.Invoke(args);
        return (MoshtrkUpdateDto)type.GetMethod("GetMoshtrackUpdateDto", BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(handler, [input, existing])!;
    }
}
