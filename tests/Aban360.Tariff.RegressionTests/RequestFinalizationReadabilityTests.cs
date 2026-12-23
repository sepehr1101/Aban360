using System.Reflection;
using Aban360.ClaimPool.Application.Features.Request.Services;
using Aban360.ClaimPool.Domain.Constants;
using Aban360.ClaimPool.Domain.Features.Land.Dto.Commands;
using Aban360.ClaimPool.Domain.Features.Request.Dto.Commands;
using Aban360.ClaimPool.Domain.Features.Request.Dto.Queries;
using Aban360.ClaimPool.Persistence.Features.Request.Queries.Contracts;
using Aban360.Common.BaseEntities;
using Aban360.Common.Exceptions;
using Aban360.Common.Literals;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

public sealed class RequestFinalizationReadabilityTests
{
    private static readonly Type ServiceType = typeof(IRequestFinalizationService).Assembly.GetType(
        "Aban360.ClaimPool.Application.Features.Request.Services.RequestFinalizationService", true)!;
    private const string Today = "1405/10/01";

    [Fact]
    public void AfterSaleUpdatesOnlyFieldsOfSelectedServicesAcrossAllCombinations()
    {
        object service = CreateService();
        MemberInfoGetDto member = new()
        {
            Id = 21, CustomerNumber = 123, ZoneId = 131420, BillId = "5562853516313", ReadingNumber = "old-reading",
            FirstName = "Old", Surname = "Name", FatherName = "Father", NationalCode = "old-id", Address = "old-address",
            PostalCode = "old-post", PhoneNumber = "old-phone", MobileNumber = "old-mobile", UsageId = 2,
            OtherUnit = 3, CommercialUnit = 4, DomesticUnit = 5, CommercialImprovement = 6, DomesticImprovement = 7,
            OverallImprovement = 8, Premises = 9, MeterDiameterId = 1, ContractualCapacity = 10,
            MainSiphon = "100", CommonSiphon1 = 1, Siphon100 = 1, Siphon125 = 2, Siphon150 = 3, Siphon200 = 4,
            Siphon5 = 5, Siphon6 = 6, Siphon7 = 7, Siphon8 = 8, SiphonRequestDateJalali = "1399/01/01",
            SiphonInstallationDateJalali = "1399/02/01", MeterInstallationDateJalali = "1398/01/01", BodySerial = "old-meter"
        };
        CustomerUpdateDto snapshot = Invoke<CustomerUpdateDto>(service, "CreateExistingCustomerSnapshot", member);
        for (int mask = 0; mask < 256; mask++)
        {
            // Use positive values other than 1 to exercise the exact legacy >0 flag rule.
            int Flag(int bit) => (mask & (1 << bit)) != 0 ? 2 : 0;
            MoshtrakOutputDto request = new()
            {
                s1 = Flag(0), s2 = Flag(1), s4 = Flag(2), s5 = Flag(3), s16 = Flag(4), s24 = Flag(5), s33 = Flag(6), s44 = Flag(7),
                FirstName = "New", Surname = "Owner", FatherName = "NewFather", MobileNumber = "new-mobile", PhoneNumber = null,
                NationalCode = "new-id", Address = "new-address", PostalCode = null, CommercialUnit = 12, DomesticUnit = 13, OtherUnit = 14,
                ImprovementCommercial = 15, ImprovementDomestic = 16, ImprovementOverall = 17, UsageId = 3, MeterDiameterId = 4,
                Siphon100 = 11, Siphon125 = 12, Siphon150 = 13, Siphon200 = 14, MainSiphon = 150, CommonSiphon = 2,
                ContractualCapacity = 20, Premises = 999, ReadingNumber = "new-reading"
            };
            CustomerUpdateDto expected = snapshot with { };
            if (Flag(0) > 0) expected = expected with { SewageRequestDateJalali = Today, MainSiphon = 150, CommonSiphon = 2 };
            if (Flag(0) > 0 || Flag(6) > 0) expected = expected with
            {
                Siphon100 = 11, Siphon125 = 12, Siphon150 = 13, Siphon200 = 14,
                Siphon5 = 0, Siphon6 = 0, Siphon7 = 0, Siphon8 = 0
            };
            if (Flag(1) > 0) expected = expected with
            {
                CommertialUnit = 12, DomesticUnit = 13, OtherUnit = 14,
                ImprovementCommertial = 15, ImprovementDomestic = 16, ImprovementOverall = 17
            };
            if (Flag(2) > 0) expected = expected with
            {
                FirstName = "New", Surname = "Owner", FatherName = "NewFather", MobileNumber = "new-mobile",
                PhoneNumber = "", NationalCode = "new-id", Address = "new-address", PostalCode = ""
            };
            if (Flag(3) > 0) expected = expected with { MeterDiameterId = 4 };
            if (Flag(4) > 0) expected = expected with { UsageSellId = 3 };
            if (Flag(5) > 0) expected = expected with { MainSiphon = 150 };
            if (Flag(7) > 0) expected = expected with { ContractualCapacity = 20 };
            Assert.Equal(expected, Invoke<CustomerUpdateDto>(service, "CreateAfterSaleCustomerUpdate", request, member));
        }
        MoshtrakOutputDto negativeFlags = new() { s1 = -1, s2 = -1, s4 = -1, s5 = -1, s16 = -1, s24 = -1, s33 = -1, s44 = -1 };
        Assert.Equal(snapshot, Invoke<CustomerUpdateDto>(service, "CreateAfterSaleCustomerUpdate", negativeFlags, member));
    }

    [Theory]
    [InlineData(0, "")]
    [InlineData(1, Today)]
    public void SaleRetainsCustomerAndDateMapping(int sewageSelected, string sewageDate)
    {
        object service = CreateService();
        MoshtrakOutputDto request = new() { ZoneId = 131420, CustomerNumber = 123, s1 = sewageSelected, UsageId = 3,
            DomesticUnit = 2, CommercialUnit = 4, ContractualCapacity = 9, MainSiphon = 125, Siphon125 = 1 };
        TrackingOutputDto tracking = new() { BillId = "5562853516313" };
        AssessmentDataOutputDto assessment = new() { X1 = "1", Y1 = "2" };
        CustomerInsertDto result = Invoke<CustomerInsertDto>(service, "CreateSaleCustomer", request, tracking, assessment);
        Assert.Equal(request.ZoneId, result.ZoneId);
        Assert.Equal(request.CustomerNumber, result.CustomerNumber);
        Assert.Equal(tracking.BillId, result.BillId);
        Assert.Equal("1", result.X);
        Assert.Equal("2", result.Y);
        Assert.Equal(3, result.UsageSellId);
        Assert.Equal(3, result.UsageConsumptionId);
        Assert.Equal(2, result.DomesticUnit);
        Assert.Equal(4, result.CommertialUnit);
        Assert.Equal(9, result.ContractualCapacity);
        Assert.Equal(125, result.MainSiphon);
        Assert.Equal(Today, result.MeterRequestDateJalali);
        Assert.Equal(sewageDate, result.SewageRequestDateJalali);
    }

    [Fact]
    public void ConfirmationValidationRetainsPriorityAndAllowedStatus()
    {
        object service = CreateService();
        TrackingOutputDto tracking = new() { StatusId = (int)TrackingStatusEnum.AmountIsConfirmed, BillId = "5562853516313" };
        Assert.Equal(ExceptionLiterals.InvalidTrackNumber, Reject(null, tracking));
        Assert.Equal(ExceptionLiterals.NotFoundAnyOpenTrack, Reject(new() { IsRegistered = true }, tracking));
        Assert.Equal(ExceptionLiterals.SetBillId, Reject(new(), tracking));
        MoshtrakOutputDto valid = new() { CustomerNumber = 123 };
        foreach (TrackingStatusEnum status in Enum.GetValues<TrackingStatusEnum>())
        {
            TrackingOutputDto candidate = tracking with { StatusId = (int)status };
            if (status == TrackingStatusEnum.AmountIsConfirmed)
                Invoke<object?>(service, "ValidateConfirmation", valid, candidate);
            else
                Assert.NotEqual(ExceptionLiterals.SetBillId, Reject(new(), candidate));
        }
        Assert.Equal(ExceptionLiterals.SetBillId, Reject(valid, tracking with { BillId = " " }));

        string Reject(MoshtrakOutputDto? request, TrackingOutputDto info)
        {
            TargetInvocationException error = Assert.Throws<TargetInvocationException>(() => Invoke<object?>(service, "ValidateConfirmation", request, info));
            return Assert.IsType<InvalidTrackingException>(error.InnerException).Message;
        }
    }

    [Fact]
    public async Task AmountConfirmationPreservesStatusRulesAndQueryOrder()
    {
        foreach (int status in Enum.GetValues<TrackingStatusEnum>().Select(value => (int)value).Append(-1))
        foreach (bool hasInstallment in new[] { false, true })
        {
            TrackingOutputDto tracking = new() { TrackNumber = 456, StringTrackNumber = "00000000456", ZoneId = 131420, StatusId = status };
            List<string> calls = new();
            IRequestFinalizationService service = (IRequestFinalizationService)CreateService((type, method, args) =>
            {
                if (type == typeof(ITrackingQueryService))
                {
                    Assert.Equal("GetLatest", method.Name);
                    Assert.Equal(123, args[0]);
                    calls.Add("tracking");
                    return Task.FromResult(tracking);
                }
                if (type == typeof(IGhestQueryService))
                {
                    Assert.Equal("Get", method.Name);
                    Assert.Equal(tracking.StringTrackNumber, args[0]);
                    Assert.Equal(tracking.ZoneId, args[1]);
                    calls.Add("installments");
                    // A zero-value installment still counts as a row.
                    return Task.FromResult<IEnumerable<InstallmentRequestDataOutputDto>>(hasInstallment ? [new(0, Today, null, 0)] : []);
                }
                if (type == typeof(IKartQueryService))
                {
                    Assert.Equal("GetAll", method.Name);
                    Assert.Equal(tracking.StringTrackNumber, args[0]);
                    Assert.Equal(tracking.ZoneId, args[1]);
                    calls.Add("kart");
                    return Task.FromResult<IEnumerable<KartGetDto>>([]);
                }
                throw new InvalidOperationException($"Unexpected query {method.Name}");
            });
            Task Confirm() => service.AmountRequestConfirmAsync(new() { TrackNumber = 123, Description = "confirm" }, 666, CancellationToken.None);
            if (!hasInstallment || status != (int)TrackingStatusEnum.CalculationConfirmed)
            {
                InvalidTrackingException error = await Assert.ThrowsAsync<InvalidTrackingException>(Confirm);
                Assert.Equal(!hasInstallment ? ExceptionLiterals.InvalidEmpyInstallment : ExceptionLiterals.InvalidStatusId, error.Message);
            }
            else
            {
                // Empty configuration guarantees the valid request stops at the persistence boundary.
                await Assert.ThrowsAsync<ArgumentIsNullException>(Confirm);
            }
            Assert.Equal(hasInstallment && status == (int)TrackingStatusEnum.CalculationConfirmed
                ? new[] { "tracking", "installments", "kart" }
                : new[] { "tracking", "installments" }, calls);
        }
    }

    [Theory]
    [InlineData(120L, 80L, 200L, true)]
    [InlineData(120L, 79L, 200L, false)]
    [InlineData(120L, 81L, 200L, false)]
    [InlineData(-120L, -80L, -200L, true)]
    [InlineData(-120L, -81L, -200L, false)]
    [InlineData(0L, 0L, 0L, true)]
    [InlineData(3000000000L, 4000000000L, 7000000000L, true)]
    public async Task AmountConfirmationRequiresInstallmentTotalToMatchFinalKartAmount(long first, long second, long payable, bool matches)
    {
        TrackingOutputDto tracking = new() { TrackNumber = 456, StringTrackNumber = "00000000456", ZoneId = 131420,
            StatusId = (int)TrackingStatusEnum.CalculationConfirmed };
        IRequestFinalizationService service = (IRequestFinalizationService)CreateService((type, method, args) =>
        {
            if (type == typeof(ITrackingQueryService)) return Task.FromResult(tracking);
            Assert.Equal(tracking.StringTrackNumber, args[0]);
            Assert.Equal(tracking.ZoneId, args[1]);
            if (type == typeof(IGhestQueryService))
                return Task.FromResult<IEnumerable<InstallmentRequestDataOutputDto>>([new(first, Today, null, 0), new(second, Today, null, 1)]);
            if (type == typeof(IKartQueryService))
                return Task.FromResult<IEnumerable<KartGetDto>>([
                    new() { Amount = 9999, DiscountAmount = 100, Sum = payable + 50 },
                    new() { Amount = 999, DiscountAmount = 0, Sum = -50 }]);
            throw new InvalidOperationException($"Unexpected query {method.Name}");
        });
        Task Confirm() => service.AmountRequestConfirmAsync(new() { TrackNumber = 456 }, 666, CancellationToken.None);
        if (matches)
        {
            // Matching totals reach the existing persistence boundary, with no configured database.
            await Assert.ThrowsAsync<ArgumentIsNullException>(Confirm);
        }
        else
        {
            InvalidTrackingException error = await Assert.ThrowsAsync<InvalidTrackingException>(Confirm);
            Assert.Equal(ExceptionLiterals.InstallmentTotalMismatch(first + second, payable), error.Message);
        }
    }

    [Theory]
    [InlineData("confirm")]
    [InlineData(null)]
    public void AmountConfirmationBuildsTheSameTrackingStep(string? description)
    {
        MethodInfo method = ServiceType.GetMethod("CreateAmountConfirmationStep", BindingFlags.NonPublic | BindingFlags.Static)!;
        TrackingInsertDuplicateDto result = (TrackingInsertDuplicateDto)method.Invoke(null, [456, description, 666])!;
        Assert.Equal(456, result.TrackNumber);
        Assert.Equal((int)TrackingStatusEnum.AmountIsConfirmed, result.StatusId);
        Assert.Equal(description, result.Description);
        Assert.Equal(666, result.UserId);
        Assert.Equal(12, result.RequestOrigin);
        Assert.True(result.IsSuccess);
        Assert.False(result.IsConsiderd);
        Assert.NotEqual(Guid.Empty, result.TrackId);
    }

    private static object CreateService(Func<Type, MethodInfo, object?[], object>? call = null)
    {
        ConstructorInfo constructor = ServiceType.GetConstructors().Single();
        object[] dependencies = constructor.GetParameters().Select(parameter =>
        {
            if (parameter.ParameterType == typeof(IConfiguration)) return (object)new ConfigurationBuilder().Build();
            if (parameter.ParameterType.IsGenericType && parameter.ParameterType.GetGenericTypeDefinition() == typeof(Microsoft.Extensions.Logging.ILogger<>))
            {
                Type logger = typeof(NullLogger<>).MakeGenericType(ServiceType);
                return logger.GetField("Instance")?.GetValue(null) ?? logger.GetProperty("Instance")!.GetValue(null)!;
            }
            AfterSaleQueryProxy proxy = (AfterSaleQueryProxy)DispatchProxy.Create(parameter.ParameterType, typeof(AfterSaleQueryProxy));
            proxy.Call = (method, args) => call is null
                ? throw new InvalidOperationException($"Unexpected query {method.Name}")
                : call(parameter.ParameterType, method, args);
            return proxy;
        }).ToArray();
        object service = constructor.Invoke(dependencies);
        ServiceType.GetField("_currentDateJalali", BindingFlags.Instance | BindingFlags.NonPublic)!.SetValue(service, Today);
        return service;
    }

    private static T Invoke<T>(object service, string method, params object?[] args) =>
        (T)ServiceType.GetMethod(method, BindingFlags.NonPublic | BindingFlags.Instance)!.Invoke(service, args)!;
}
