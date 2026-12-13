using System.Net;
using System.Data;
using System.Reflection;
using Aban360.Common.ApplicationUser;
using Aban360.Common.BaseEntities;
using Aban360.Common.Db.Services.Dtos;
using Aban360.Common.Exceptions;
using Aban360.Common.Literals;
using Aban360.OldCalcPool.Domain.Constants;
using Aban360.OldCalcPool.Domain.Features.Processing.Dto.Commands;
using Aban360.OldCalcPool.Domain.Features.Processing.Dto.Queries.Input;
using Aban360.OldCalcPool.Domain.Features.Processing.Dto.Queries.Output;
using Aban360.OldCalcPool.Domain.Features.WaterReturn.Dto.Commands;
using Aban360.OldCalcPool.Domain.Features.WaterReturn.Dto.Queries;
using Aban360.OldCalcPools.Domain.Features.WaterReturn.Dto.Queries;
using Aban360.ReportPool.Domain.Features.InvoiceInfo.Dto;
using Aban360.UserPool.Domain.Features.Auth.Entities;
using FluentValidation;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Configuration;
using Xunit;
using ReportZoneAndCustomer = Aban360.ReportPool.Domain.Features.Transactions.ZoneIdAndCustomerNumberOutputDto;

public sealed class BillBalanceTransactionTests
{
    private const int Zone = 131302;
    private const int Customer = 42;
    private const string BillId = "1234567890123";
    private const int Amount = 123450;

    [Fact]
    public async Task InstantBillWritesUseTheLockTransactionWithoutOpeningOrCommittingAnother()
    {
        AuxiliarySqlState state = CreateState();
        await Execute(state, "issue-now");
        AssertCommittedBalances(state, Amount);
        Assert.Equal(0, state.Report.FactoryCalls);
        Assert.Single(state.Report.Events, item => item == "Commit");
    }

    [Theory]
    [InlineData("issue-bill")]
    [InlineData("issue-free")]
    public async Task DiscountIsWrittenOnceBeforeTheWarehouseBillWithoutChangingMoneyWrites(string operation)
    {
        AuxiliarySqlState baseline = CreateState();
        AuxiliarySqlState discounted = CreateState();
        await Execute(baseline, operation);
        await Execute(discounted, operation, discount: IssueDiscount());

        AssertCommittedBalances(discounted, Amount);
        Assert.DoesNotContain(baseline.Report.Commands, command => IsDiscountInsert(command.Sql));
        int discountIndex = discounted.Report.Commands.FindIndex(command => IsDiscountInsert(command.Sql));
        Assert.Equal(1, discountIndex);
        Dictionary<string, object> discountParameters =
            Assert.Single(discounted.Report.Commands, command => IsDiscountInsert(command.Sql)).Parameters;
        Assert.Equal(17m, discountParameters["IdBedbes"]);
        Assert.Equal(918m, discountParameters["Barge"]);
        Assert.Equal("1405/02/02", discountParameters["DateBed"]);
        Assert.Equal(55m, discountParameters["Baha"]);
        Assert.Equal(1m, discountParameters["AbBaha"]);
        Assert.Equal(7m, discountParameters["FasBaha"]);
        Assert.Equal(2m, discountParameters["ZaribFasl"]);

        (string warehouseSql, Dictionary<string, object> warehouseParameters, _) = discounted.Report.Commands[discountIndex + 1];
        Assert.Contains("k.Id_bedbes = b.Id", warehouseSql);
        Assert.Equal(8m, warehouseParameters["JavaniDiscount"]);
        Assert.Equal(7m, warehouseParameters["AvarezDiscount"]);
        Assert.Equal(baseline.Report.Commands[0].Parameters["Baha"], discounted.Report.Commands[0].Parameters["Baha"]);
        Assert.Equal(baseline.Report.Commands[0].Parameters["Pard"], discounted.Report.Commands[0].Parameters["Pard"]);
        Assert.Equal(baseline.Report.Commands[0].Parameters["Jam"], discounted.Report.Commands[0].Parameters["Jam"]);
    }

    [Theory]
    [InlineData("issue-bill", false)]
    [InlineData("issue-free", false)]
    [InlineData("issue-bill", true)]
    [InlineData("issue-free", true)]
    public async Task DiscountAndBillRollBackWhenDiscountInsertFailsOrWarehouseWouldInsertTwice(string operation, bool duplicateWarehouse)
    {
        AuxiliarySqlState state = CreateState();
        if (duplicateWarehouse)
        {
            state.Report.AffectedRows = sql => sql.Contains("insert into [CustomerWarehouse].dbo.Bills", StringComparison.OrdinalIgnoreCase) ? 2 : 1;
            await Assert.ThrowsAsync<InvalidBillCommandException>(() => Execute(state, operation, discount: IssueDiscount()));
        }
        else
        {
            state.Report.Mode = "failure";
            state.Report.At = 2;
            await Assert.ThrowsAsync<InvalidOperationException>(() => Execute(state, operation, discount: IssueDiscount()));
        }

        Assert.Single(state.Report.Commands, command => IsDiscountInsert(command.Sql));
        Assert.DoesNotContain(state.Report.Commands, command => IsWarehouseBalance(command.Sql) || IsRegionalBalance(command.Sql));
        Assert.Contains("Rollback", state.Report.Events);
        Assert.False(state.Report.Committed);
    }

    private static bool IsDiscountInsert(string sql) => sql.Contains("INSERT INTO [131302].dbo.kasr_ha", StringComparison.OrdinalIgnoreCase);

    private static AbBahaCalculationDetails IssueDiscount() => new()
    {
        Customer = new CustomerInfoOutputDto(), SumItems = Amount, DiscountSum = 55,
        AbBahaDiscount = 1, HotSeasonDiscount = 2, HotSeasonFazelabDiscount = 3, FazelabDiscount = 4,
        AbonmanAbDiscount = 5, AbonmanFazelabDiscount = 6, AvarezDiscount = 7, JavaniDiscount = 8,
        BoodjeDiscount = 9, MaliatDiscount = 10,
    };

    [Theory]
    [InlineData("confirm", -Amount)]
    [InlineData("remove-return", Amount)]
    [InlineData("remove-bill", -Amount)]
    [InlineData("issue-bill", Amount)]
    [InlineData("issue-free", Amount)]
    public async Task BothBalancesReceiveTheSameDeltaAndEveryWriteSharesTheTransaction(string operation, int delta)
    {
        AuxiliarySqlState state = CreateState();
        await Execute(state, operation);

        AssertCommittedBalances(state, delta);
        if (operation == "remove-bill")
            Assert.Contains(state.Report.Commands, command => command.Sql.Contains(".dbo.Hbedbes", StringComparison.OrdinalIgnoreCase));
        else if (operation is "confirm" or "remove-return")
            Assert.Contains(state.Report.Commands, command => IsAtlasAutoBack(command.Sql));
        else
        {
            Assert.Contains("[131302].dbo.bed_bes", state.Report.Commands[0].Sql, StringComparison.OrdinalIgnoreCase);
            Assert.Contains("[CustomerWarehouse].dbo.Bills", state.Report.Commands[1].Sql, StringComparison.OrdinalIgnoreCase);
            Assert.Equal(17, state.Report.Commands[1].Parameters["BedBesId"]);
        }
    }

    [Theory]
    [InlineData("confirm")]
    [InlineData("remove-return")]
    [InlineData("remove-bill")]
    [InlineData("issue-bill")]
    [InlineData("issue-free")]
    public async Task FailureAtEitherBalanceOrAtTheFinalWritePreventsCommit(string operation)
    {
        AuxiliarySqlState successful = CreateState();
        await Execute(successful, operation);
        int warehouseWrite = successful.Report.Commands.FindIndex(command => IsWarehouseBalance(command.Sql)) + 1;
        int regionalWrite = successful.Report.Commands.FindIndex(command => IsRegionalBalance(command.Sql)) + 1;
        Assert.True(warehouseWrite > 0 && regionalWrite > 0);

        foreach (int failedStep in new[] { warehouseWrite, regionalWrite, successful.Report.Commands.Count })
        {
            AuxiliarySqlState failed = CreateState();
            failed.Report.Mode = "failure";
            failed.Report.At = failedStep;
            InvalidOperationException error = await Assert.ThrowsAsync<InvalidOperationException>(() => Execute(failed, operation));

            Assert.Equal("sql-step-failed", error.Message);
            Assert.Equal(failedStep, failed.Report.Commands.Count);
            Assert.All(failed.Report.Commands, command => Assert.True(command.SameTransaction));
            Assert.False(failed.Report.Committed);
            Assert.True(failed.Report.TransactionDisposed);
            Assert.True(failed.Report.ConnectionDisposed);
            if (operation is "issue-bill" or "issue-free")
                Assert.Contains("Rollback", failed.Report.Events);
        }
    }

    [Theory]
    [InlineData("confirm", true)]
    [InlineData("remove-return", true)]
    [InlineData("remove-bill", false)]
    public async Task ASecondBalanceUpdatingZeroRowsDisposesTheTransactionWithoutCommitting(string operation, bool failRegional)
    {
        AuxiliarySqlState state = CreateState();
        Func<string, int> defaultRows = state.Report.AffectedRows!;
        state.Report.AffectedRows = sql => (failRegional ? IsRegionalBalance(sql) : IsWarehouseBalance(sql)) ? 0 : defaultRows(sql);

        await Assert.ThrowsAsync<InvalidCustomerCommandException>(() => Execute(state, operation));
        Assert.Contains(state.Report.Commands, command => IsRegionalBalance(command.Sql));
        Assert.Contains(state.Report.Commands, command => IsWarehouseBalance(command.Sql));
        Assert.False(state.Report.Committed);
        Assert.True(state.Report.TransactionDisposed);
    }

    [Theory]
    [InlineData(false, 0, false)]
    [InlineData(false, 63, false)]
    [InlineData(false, 64, true)]
    [InlineData(true, 0, false)]
    public async Task RepeatedSystemReturnHonorsAdminAndActiveRole64(bool admin, int roleId, bool expired)
    {
        AuxiliarySqlState state = CreateState();
        AppUserManual user = new() { IsAdmin = admin };
        UserRole[] roles = roleId == 0 ? [] : [new() { RoleId = roleId, Role = new Role { ValidTo = expired ? new DateTime(2020, 1, 1) : null } }];

        if (admin)
        {
            await Execute(state, "confirm", user: user, roles: roles, previouslyReturned: true);
            AssertCommittedBalances(state, -Amount);
        }
        else
        {
            ReturnedBillException error = await Assert.ThrowsAsync<ReturnedBillException>(
                () => Execute(state, "confirm", user: user, roles: roles, previouslyReturned: true));
            Assert.Equal(ExceptionLiterals.InvalidBillIdToReturn, error.Message);
            Assert.Empty(state.Report.Events);
        }
    }

    [Fact]
    public async Task ActiveRole64CanReturnAnAlreadyReturnedBill()
    {
        AuxiliarySqlState state = CreateState();
        await Execute(state, "confirm", roles: [new UserRole { RoleId = 64, Role = new Role() }], previouslyReturned: true);
        AssertCommittedBalances(state, -Amount);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(25)]
    public async Task SystemReturnCopiesRegionalConsumptionAndReversesItInWarehouse(int consumption)
    {
        AuxiliarySqlState state = CreateState();
        await Execute(state, "confirm", returnConsumption: consumption);

        var regionalInsert = Assert.Single(state.Report.Commands, command =>
            command.Sql.Contains("INSERT INTO [131302].dbo.REPAIR", StringComparison.OrdinalIgnoreCase));
        Assert.Equal((decimal)consumption, regionalInsert.Parameters["Masraf"]);

        var warehouseInsert = Assert.Single(state.Report.Commands, command =>
            command.Sql.Contains("insert into [CustomerWarehouse].dbo.Bills", StringComparison.OrdinalIgnoreCase));
        Assert.Contains("IIF(type in(1,9) or (type=4 and elat=1) or (type=6 and elat =1),1,-1)*b.masraf Consumption",
            warehouseInsert.Sql, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("from [131302].dbo.REPAIR b", warehouseInsert.Sql, StringComparison.OrdinalIgnoreCase);
        Assert.True(regionalInsert.SameTransaction && warehouseInsert.SameTransaction);
    }

    [Fact]
    public async Task AConfirmedRequestCannotBeConfirmedAgainEvenByAnAdmin()
    {
        AuxiliarySqlState state = CreateState();
        ReturnedBillException error = await Assert.ThrowsAsync<ReturnedBillException>(
            () => Execute(state, "confirm", user: new AppUserManual { IsAdmin = true }, previouslyConfirmed: true));
        Assert.Equal(ExceptionLiterals.InvalidReturnDuplicate, error.Message);
        Assert.Empty(state.Report.Events);
    }

    [Theory]
    [InlineData(WaterReturnTransactionKind.SystemReturn)]
    [InlineData(WaterReturnTransactionKind.ManualReturn)]
    [InlineData(WaterReturnTransactionKind.PositiveModification)]
    public async Task OnlySystemReturnRequiresMatchingRegionalAndWarehouseRows(WaterReturnTransactionKind kind)
    {
        AuxiliarySqlState state = CreateState();
        if (kind == WaterReturnTransactionKind.SystemReturn)
        {
            ReturnedBillException error = await Assert.ThrowsAsync<ReturnedBillException>(
                () => Execute(state, "confirm", kind: kind, mismatch: true));
            Assert.Equal(ExceptionLiterals.InvalidBillIdToReturn, error.Message);
            Assert.Empty(state.Report.Events);
        }
        else
        {
            await Execute(state, "confirm", kind: kind, mismatch: true, previouslyReturned: true);
            AssertCommittedBalances(state, -Amount);
        }
    }

    [Theory]
    [InlineData(WaterReturnTransactionKind.ManualReturn, false)]
    [InlineData(WaterReturnTransactionKind.PositiveModification, true)]
    public async Task FinalConfirmationCarriesTheSelectedCauseWithoutChangingBalanceWrites(WaterReturnTransactionKind kind, bool positive)
    {
        AuxiliarySqlState state = CreateState();
        await Execute(state, "confirm", kind: kind, modifyCauseId: positive ? 19 : null,
            modifyCauseTitle: positive ? "Positive correction" : null);
        var warehouse = Assert.Single(state.Report.Commands, command =>
            command.Sql.Contains("insert into [CustomerWarehouse].dbo.Bills", StringComparison.OrdinalIgnoreCase));
        Assert.Equal(positive, warehouse.Parameters["IsPositiveModification"]);
        Assert.Equal(positive ? 19 : (object)DBNull.Value, warehouse.Parameters["ModifyCauseId"]);
        Assert.Equal(positive ? "Positive correction" : (object)DBNull.Value, warehouse.Parameters["ModifyCauseTitle"]);
        Assert.DoesNotContain(state.Report.Commands, command =>
            command.Sql.Contains("INSERT INTO [131302].dbo.[autoback]", StringComparison.OrdinalIgnoreCase) &&
            command.Sql.Contains("ModifyCauseId", StringComparison.OrdinalIgnoreCase));
        AssertCommittedBalances(state, -Amount);
    }

    internal static AuxiliarySqlState CreateState()
    {
        AuxiliarySqlState state = new();
        state.Report.RequireSameConnection = true;
        state.Report.AffectedRows = sql => IsAtlasAutoBack(sql) ? 3 : 1;
        return state;
    }

    private static bool IsAtlasAutoBack(string sql) =>
        sql.Contains("[Atlas].dbo.AutoBack", StringComparison.OrdinalIgnoreCase);

    private static bool IsWarehouseBalance(string sql) =>
        sql.Contains("CustomerWarehouse.dbo.WaterDebt", StringComparison.OrdinalIgnoreCase);

    private static bool IsRegionalBalance(string sql) =>
        sql.TrimStart().StartsWith("Update [131302].dbo.members", StringComparison.OrdinalIgnoreCase) &&
        sql.Contains("bed_bes", StringComparison.OrdinalIgnoreCase);

    private static void AssertCommittedBalances(AuxiliarySqlState state, int delta)
    {
        Dictionary<string, object> warehouse = Assert.Single(state.Report.Commands, command => IsWarehouseBalance(command.Sql)).Parameters;
        Dictionary<string, object> regional = Assert.Single(state.Report.Commands, command => IsRegionalBalance(command.Sql)).Parameters;
        Assert.Equal(BillId, warehouse["billId"]);
        Assert.Equal(Zone, regional["ZoneId"]);
        Assert.Equal(Customer, regional["CustomerNumber"]);
        Assert.Equal(delta, Convert.ToInt64(warehouse["amount"]));
        Assert.Equal(delta, Convert.ToInt64(regional["amount"]));
        Assert.All(state.Report.Commands, command => Assert.True(command.SameTransaction));
        Assert.True(state.Report.Committed);
        Assert.True(state.Report.Events.IndexOf("Commit") > state.Report.Events.IndexOf("Execute" + state.Report.Commands.Count));
        Assert.Empty(state.Main.Commands);
    }

    internal static async Task Execute(AuxiliarySqlState state, string operation,
        AppUserManual? user = null, UserRole[]? roles = null, bool previouslyReturned = false,
        bool previouslyConfirmed = false, bool mismatch = false,
        WaterReturnTransactionKind kind = WaterReturnTransactionKind.SystemReturn, decimal returnConsumption = 0,
        AbBahaCalculationDetails? discount = null, int? modifyCauseId = null, string? modifyCauseTitle = null)
    {
        RepairGetDto repair = new()
        {
            Id = 17, Town = Zone, Radif = Customer, Baha = Amount, JalaseNo = 111,
            PriDate = "1405/01/01", TodayDate = "1405/02/01", DateBed = "1405/02/02",
            Masraf = returnConsumption, Type = "5",
        };
        AutoBackGetByBargeDto[] atlasRows = Enumerable.Range(1, 3).Select(index => new AutoBackGetByBargeDto
        {
            Id = index, Town = Zone, Radif = Customer, JalaseNo = repair.JalaseNo, Baha = Amount,
            IsConfirmed = previouslyConfirmed, TransactionKind = kind,
            ModifyCauseId = modifyCauseId, ModifyCauseTitle = modifyCauseTitle,
        }).ToArray();
        MemberInfoGetDto member = new() { ZoneId = Zone, CustomerNumber = Customer, BillId = BillId, ZoneTitle = "Test zone" };
        HttpContextAccessor context = new() { HttpContext = new DefaultHttpContext() };
        context.HttpContext.Connection.RemoteIpAddress = IPAddress.Loopback;

        object Resolve(ParameterInfo parameter)
        {
            Type type = parameter.ParameterType;
            if (type == typeof(IHttpContextAccessor)) return context;
            if (type == typeof(IConfiguration)) return new ConfigurationBuilder().Build();
            if (type == typeof(IValidator<WaterReturedRemoveInputDto>)) return new InlineValidator<WaterReturedRemoveInputDto>();
            return BillingQueryStub.For(type, method => method.Name switch
            {
                "IsUserInZone" => Task.FromResult<IEnumerable<int>>([Zone]),
                "IsOperationValid" => Task.FromResult(true),
                "GetAfterDate" => Task.FromResult(0),
                "GetIncludeRoles" => Task.FromResult<ICollection<UserRole>>(roles ?? []),
                "GetByConfirmNumber" when type.Name == "IAutoBackQueryService" => Task.FromResult<IEnumerable<AutoBackGetByBargeDto>>(atlasRows),
                "GetByConfirmNumber" => Task.FromResult(repair),
                "Get" when type.Name == "IRepairQueryService" => Task.FromResult(repair),
                "Get" when type.Name == "ICommonMemberQueryService" => Task.FromResult(member),
                "Get" when type.Name == "IBedBesQueryService" => Task.FromResult<IEnumerable<BedBesCreateDto>>(
                    [new BedBesCreateDto { Id = 16, Town = Zone, Radif = Customer, Del = true }]),
                "GetByDateInterval" => Task.FromResult<IEnumerable<BedBesWithDelOutputDto>>(
                    [new BedBesWithDelOutputDto { Id = 16, IsReturned = previouslyReturned }]),
                "GetReturnedId" => Task.FromResult<IEnumerable<BillsOldDbDelUpdateDto>>(mismatch
                    ? [] : [new BillsOldDbDelUpdateDto(16, Zone, Customer, 1, previouslyReturned || operation == "remove-return")]),
                "GetReturnedBill" => Task.FromResult(new BillsOldDbDelUpdateDto(17, Zone, Customer, 2, false)),
                "GetZoneIdAndCustomerNumber" => Task.FromResult(new ReportZoneAndCustomer(Zone, Customer)),
                "GetToRemove" => Task.FromResult(new RemoveBillDataInputDto
                {
                    Id = 17, ZoneId = Zone, CustomerNumber = Customer, BillId = BillId, Baha = Amount,
                    PreviousDateJalali = repair.PriDate, CurrentDateJalali = repair.TodayDate, RegisterDateJalali = repair.DateBed,
                }),
                "GetPrevious" => Task.FromResult(new BedBesWithConsumptionOutputDto
                {
                    ZoneId = Zone, CustomerNumber = Customer, CurrentDateJalali = repair.PriDate,
                }),
                _ => throw new InvalidOperationException($"Unexpected test dependency: {type.Name}.{method.Name}")
            });
        }

        T Handler<T>()
        {
            ConstructorInfo constructor = typeof(T).GetConstructors().Single();
            return (T)constructor.Invoke(constructor.GetParameters().Select(Resolve).ToArray());
        }

        WorkflowRecordingConnectionBase.Current.Value = state;
        try
        {
            user ??= new AppUserManual();
            switch (operation)
            {
                case "confirm":
                    await Handler<ReturnTransactionFixture.ReturnBillSetConfirmHandler>().Handle(
                        new ReturnBillSetConfirmInputDto { ConfirmedNumber = 111, IsConfirmed = true }, user, CancellationToken.None);
                    break;
                case "remove-return":
                    await Handler<ReturnTransactionFixture.ReturnedBillRemoveHandler>().Handle(
                        new WaterReturedRemoveInputDto { ZoneId = Zone, CustomerNumber = Customer, Id = 17, BillId = BillId },
                        user, CancellationToken.None);
                    break;
                case "remove-bill":
                    await Handler<ReturnTransactionFixture.BillRemovalService>().RemoveBillAsync(
                        new RemoveBillInputDto { Id = 17, BillId = BillId }, user, CancellationToken.None);
                    break;
                case "issue-bill":
                case "issue-free":
                case "issue-now":
                    ReturnTransactionFixture.BillGenerationService service = Handler<ReturnTransactionFixture.BillGenerationService>();
                    bool isFree = operation is "issue-free" or "issue-now";
                    string methodName = isFree ? "FreeGenerateBillExecSql" : "GenerateBillSqlCommands";
                    MethodInfo write = service.GetType().GetMethod(methodName, BindingFlags.Instance | BindingFlags.NonPublic)!;
                    BedBesCreateDto bedBes = new()
                    {
                        Town = Zone, Radif = Customer, Barge = 918, Baha = Amount, Pard = 200000, Jam = 200500,
                        ShGhabs1 = BillId, TodayDate = repair.TodayDate, DateBed = repair.DateBed,
                    };
                    KasrHaDto kasrHa = new();
                    if (discount is not null)
                    {
                        CustomerLastInfoGetDto customer = new()
                        {
                            ZoneId = Zone, CustomerNumber = Customer, BillId = BillId,
                            LastMeterDateJalali = repair.PriDate, LastMeterNumber = 100,
                        };
                        object issueInput = isFree
                            ? new FreeGenerateBillInputDto { PreviousDateJalali = repair.PriDate, CurrentDateJalali = repair.TodayDate }
                            : new GenerateBillInputDto();
                        MethodInfo buildDiscount = service.GetType().GetMethod(isFree ? "FreeGenerateBillGerKasrHa" : "GenerateBillGerKasrHa",
                            BindingFlags.Instance | BindingFlags.NonPublic)!;
                        kasrHa = (KasrHaDto)buildDiscount.Invoke(service, [customer, discount, issueInput, bedBes])!;
                    }
                    List<object?> arguments =
                    [
                        new ZoneIdAndCustomerNumber(Zone, Customer),
                        bedBes,
                        kasrHa,
                        new ContorUpdateDto { ZoneId = Zone, CustomerNumber = Customer, CurrentDateJalali = repair.TodayDate },
                        discount ?? new AbBahaCalculationDetails(),
                        user, 0, "Test bill",
                    ];
                    if (operation == "issue-now")
                    {
                        IDbConnection connection = state.Report.Connection;
                        if (connection.State != ConnectionState.Open)
                        {
                            connection.Open();
                        }
                        using IDbTransaction lockTransaction = connection.BeginTransaction(IsolationLevel.ReadUncommitted);
                        arguments.Add(lockTransaction);
                        await (Task)write.Invoke(service, arguments.ToArray())!;
                        Assert.False(state.Report.Committed);
                        lockTransaction.Commit();
                    }
                    else
                    {
                        if (isFree)
                        {
                            arguments.Add(null);
                        }
                        await (Task)write.Invoke(service, arguments.ToArray())!;
                    }
                    break;
                default:
                    throw new ArgumentOutOfRangeException(nameof(operation));
            }
        }
        finally
        {
            WorkflowRecordingConnectionBase.Current.Value = null;
        }
    }

}

public class BillingQueryStub : DispatchProxy
{
    private Func<MethodInfo, object?[], object> respond = null!;

    internal static object For(Type contract, Func<MethodInfo, object> respond)
        => For(contract, (method, _) => respond(method));

    internal static object For(Type contract, Func<MethodInfo, object?[], object> respond)
    {
        BillingQueryStub proxy = (BillingQueryStub)Create(contract, typeof(BillingQueryStub));
        proxy.respond = respond;
        return proxy;
    }

    protected override object Invoke(MethodInfo? targetMethod, object?[]? args) => respond(targetMethod!, args ?? []);
}
