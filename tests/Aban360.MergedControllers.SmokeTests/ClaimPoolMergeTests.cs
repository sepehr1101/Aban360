using System.Reflection;
using System.Security.Claims;
using Aban360.Api.Controllers.V1.ClaimPool;
using Aban360.BlobPool.Persistence.Features.DmsServices.Queries.Contracts;
using Aban360.ClaimPool.Application.Extentions;
using Aban360.ClaimPool.Application.Features.Metering.Validations;
using Aban360.ClaimPool.Domain.Features.Metering.Dto.Commands;
using Aban360.ClaimPool.Application.Features.Request.Handler.Queries.Contracts;
using Aban360.ClaimPool.Domain.Features.Request.Dto.Queries;
using Aban360.ClaimPool.GatewayAdhoc.Extensions;
using Aban360.ClaimPool.GatewayAdhoc.Features.Metering.Queries.Contracts;
using Aban360.ClaimPool.Persistence.Extensions;
using Aban360.Common.BaseEntities;
using Aban360.Common.Categories.ApiResponse;
using Aban360.Common.Contracts;
using Aban360.Common.Db.Extensions;
using Aban360.OldCalcPool.Persistence.Features.Processing.Queries.Contracts;
using FluentMigrator;
using FluentValidation;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

public sealed class ClaimPoolMergeTests
{
    [Fact]
    public void ClaimPoolServicesAndMigrationAreDiscoveredOnce()
    {
        ServiceCollection services = new();
        services.AddCommonDbInjections();
        services.AddClaimPoolApplicationInjections();
        services.AddClaimPoolPersistenceInjections();
        services.AddClaimPoolGatewayInjections();

        Assert.Single(services.Where(s => s.ServiceType == typeof(IAssessmentTaskGetAllHandler)));
        Assert.Single(services.Where(s => s.ServiceType == typeof(IWaterMeterGetByInfoForTariffCalcDetailAddhoc)));
        Assert.Single(services.Where(s => s.ServiceType == typeof(IKartableStatusQueryService)));
        Assert.Single(services.Where(s => s.ServiceType == typeof(ILegacyZoneLookup)));
        Assert.Single(services.Where(s => s.ServiceType == typeof(IVariabService)));

        MethodInfo discovery = typeof(MigrationRunner).GetMethod("GetMigrationAssemblies", BindingFlags.Static | BindingFlags.NonPublic)!;
        Assembly[] assemblies = Assert.IsType<Assembly[]>(discovery.Invoke(null, null));
        Assembly claimPool = Assert.Single(assemblies.Where(a => a.GetName().Name == "Aban360.ClaimPool"));
        Assert.Same(claimPool, typeof(AssessmentTasksOutputDto).Assembly);
        Assert.Same(claimPool, typeof(IWaterMeterGetByInfoForTariffCalcDetailAddhoc).Assembly);
        Assert.Single(claimPool.GetTypes().Where(t => t.GetCustomAttribute<MigrationAttribute>()?.Version == 1403112101));
    }

    [Fact]
    public void ClaimPoolValidatorsStopAtFirstRuleAndClassFailure()
    {
        Type[] validators = typeof(IAssessmentTaskGetAllHandler).Assembly.GetTypes()
            .Where(type => !type.IsAbstract && type.BaseType?.IsConstructedGenericType == true &&
                type.BaseType.GetGenericTypeDefinition().FullName == "Aban360.ClaimPool.Application.Features.Base.BaseValidator`1")
            .ToArray();

        Assert.Equal(20, validators.Length);
        foreach (Type validatorType in validators)
        {
            object validator = Activator.CreateInstance(validatorType)!;
            Assert.Equal(CascadeMode.Stop, validatorType.GetProperty("RuleLevelCascadeMode")!.GetValue(validator));
            Assert.Equal(CascadeMode.Stop, validatorType.GetProperty("ClassLevelCascadeMode")!.GetValue(validator));
        }
    }

    [Fact]
    public void InputValidationKeepsFirstFailureAndAcceptsValidValues()
    {
        MeterTypeCreateValidator meterType = new();
        Assert.Equal("Id", Assert.Single(meterType.Validate(new MeterTypeCreateDto()).Errors).PropertyName);
        Assert.Equal("Title", Assert.Single(meterType.Validate(new MeterTypeCreateDto { Id = 1 }).Errors).PropertyName);
        Assert.True(meterType.Validate(new MeterTypeCreateDto { Id = 1, Title = "Meter" }).IsValid);

        WaterMeterInstallationMethodCreateValidator installation = new();
        Assert.Single(installation.Validate(new WaterMeterInstallationMethodCreateDto()).Errors);
        Assert.Single(installation.Validate(new WaterMeterInstallationMethodCreateDto { Title = new string('x', 256) }).Errors);
        Assert.True(installation.Validate(new WaterMeterInstallationMethodCreateDto { Title = new string('x', 255) }).IsValid);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task AssessmentTaskPreservesArchiveTitlesInResponse(bool empty)
    {
        AssessmentTasksOutputDto result = new() { Usages = [new NumericDictionary(9, "Usage")] };
        NumericDictionary[] titles = empty ? [] : [new NumericDictionary(3, "Archive")];
        int archiveCalls = 0;
        using CancellationTokenSource cancellation = new();
        ConstructorInfo constructor = Assert.Single(typeof(AssessmentController).GetConstructors());
        object[] arguments = constructor.GetParameters().Select(parameter =>
        {
            Type contract = parameter.ParameterType;
            if (contract == typeof(IHttpContextAccessor))
                return new HttpContextAccessor();

            return BillingQueryStub.For(contract, (method, args) =>
            {
                if (contract == typeof(IAssessmentTaskGetAllHandler) && method.Name == "Handle")
                {
                    Assert.Equal(123, args[0]);
                    Assert.Equal(cancellation.Token, args[1]);
                    return Task.FromResult(result);
                }
                if (contract == typeof(IOpenKmMetaDataQueryServices) && method.Name == "GetFileTitles")
                {
                    archiveCalls++;
                    return Task.FromResult<IEnumerable<NumericDictionary>>(titles);
                }
                throw new InvalidOperationException(method.Name);
            });
        }).ToArray();
        AssessmentController controller = Assert.IsType<AssessmentController>(constructor.Invoke(arguments));
        controller.ControllerContext = new ControllerContext
        {
            HttpContext = new DefaultHttpContext
            {
                User = new ClaimsPrincipal(new ClaimsIdentity([new Claim(ClaimTypes.Name, "123")], "test")),
            },
        };

        OkObjectResult response = Assert.IsType<OkObjectResult>(await controller.GetAll(cancellation.Token));
        ApiResponseEnvelope<AssessmentTasksOutputDto> envelope =
            Assert.IsType<ApiResponseEnvelope<AssessmentTasksOutputDto>>(response.Value);
        Assert.Equal(titles, envelope.Data!.ArchiveFileTypes);
        NumericDictionary usage = Assert.Single(envelope.Data.Usages);
        Assert.Equal(9, usage.Id);
        Assert.Equal("Usage", usage.Title);
        Assert.Equal(1, archiveCalls);
    }
}
