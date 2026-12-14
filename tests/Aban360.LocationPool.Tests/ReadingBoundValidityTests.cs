using System.Data;
using Aban360.Common.BaseEntities;
using Aban360.Common.Db.Services;
using Aban360.Common.Db.Services.Dtos;
using Aban360.Common.Exceptions;
using Aban360.Common.Literals;
using Aban360.LocationPool.Application.Extensions;
using Aban360.LocationPool.Application.Features.MainHierarchy.Services;
using Aban360.LocationPool.Domain.Features.MainHierarchy.Dto.Commands;
using Aban360.LocationPool.Domain.Features.MainHierarchy.Entities;
using Aban360.LocationPool.Persistence.Features.MainHierarchy.Commands.Contracts;
using Aban360.LocationPool.Persistence.Features.MainHierarchy.Queries.Contracts;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

public sealed class ReadingBoundValidityTests
{
    [Theory]
    [InlineData("0001", "0004", "0001", "0002", "0003", "0004", true)]
    [InlineData("0001", "0004", "0003", "0004", "0001", "0002", true)]
    [InlineData("0001", "0004", "0001", "0001", "0003", "0004", false)]
    [InlineData("0001", "0004", "0001", "0003", "0003", "0004", false)]
    [InlineData("0001", "0004", "0001", "0004", "0002", "0003", false)]
    [InlineData("0001", "0004", "0002", "0002", "0003", "0004", false)]
    [InlineData("0001", "0005", "0001", "0002", "0003", "0004", false)]
    [InlineData("0001", "0004", "0001", "0002", "0003", "0005", false)]
    [InlineData("0001", "0004", "0001", "0002", "0003", "0002", false)]
    [InlineData("0001", "0004", "0001", "0002", "0003", "004", false)]
    [InlineData("0001", "0004", "0001", "0002", "0003", "00A4", false)]
    [InlineData("0001", "0004", "0001", "0002", "0003", "", false)]
    [InlineData("9999999998", "9999999999", "9999999998", "9999999998", "9999999999", "9999999999", true)]
    public async Task ValidationRequiresAnExactPartition(string from, string to, string firstFrom, string firstTo,
        string secondFrom, string secondTo, bool valid)
    {
        Store store = new();
        store.Source.FromReadingNumber = from;
        store.Source.ToReadingNumber = to;
        store.Blocks.AddRange([NewBlock(store.Source, firstFrom, firstTo), NewBlock(store.Source, secondFrom, secondTo)]);
        using ServiceProvider provider = CreateProvider(store);
        using IServiceScope scope = provider.CreateScope();
        IReadingBoundService service = scope.ServiceProvider.GetRequiredService<IReadingBoundService>();
        ReadingBoundIsValidUpdateDto input = new() { Id = store.Source.Id };

        if (valid)
        {
            store.Source.IsValid = false;
            await service.ValidateAsync(input, CancellationToken.None);
        }
        else
        {
            await Assert.ThrowsAsync<ReadingException>(() => service.ValidateAsync(input, CancellationToken.None));
        }

        Assert.Equal(valid, store.Source.IsValid);
    }

    [Fact]
    public async Task EmptyBoundFailsValidationAndLosesValidity()
    {
        Store store = new();
        using ServiceProvider provider = CreateProvider(store);
        using IServiceScope scope = provider.CreateScope();
        IReadingBoundService service = scope.ServiceProvider.GetRequiredService<IReadingBoundService>();

        await Assert.ThrowsAsync<ReadingException>(() =>
            service.ValidateAsync(new ReadingBoundIsValidUpdateDto { Id = store.Source.Id }, CancellationToken.None));
        Assert.False(store.Source.IsValid);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task ZeroCustomerCountInvalidatesAnOtherwiseCompletePartition(bool emptyBound)
    {
        Store store = new();
        ReadingBlock first = NewBlock(store.Source, "0001", "0002");
        store.Blocks.AddRange([first, NewBlock(store.Source, "0003", "0004")]);
        if (emptyBound)
            store.Source.CustomerCount = 0;
        else
            first.CustomerCount = 0;

        using ServiceProvider provider = CreateProvider(store);
        using IServiceScope scope = provider.CreateScope();
        IReadingBoundService service = scope.ServiceProvider.GetRequiredService<IReadingBoundService>();
        ReadingException error = await Assert.ThrowsAsync<ReadingException>(() =>
            service.ValidateAsync(new ReadingBoundIsValidUpdateDto { Id = store.Source.Id }, CancellationToken.None));
        Assert.Equal(ExceptionLiterals.InvalidZeroCustomer, error.Message);
        Assert.False(store.Source.IsValid);
    }

    [Fact]
    public async Task BoundCreationAndUpdateLeaveBoundUnvalidated()
    {
        Store store = new();
        using ServiceProvider provider = CreateProvider(store);
        using IServiceScope scope = provider.CreateScope();
        IReadingBoundService service = scope.ServiceProvider.GetRequiredService<IReadingBoundService>();

        await service.CreateAsync(new ReadingBoundCreateDto
            { Title = "New", ZoneId = 17, FromReadingNumber = "0001", ToReadingNumber = "0004" }, CancellationToken.None);
        ReadingBound created = Assert.Single(store.CreatedBounds);
        Assert.False(created.IsValid);
        Assert.Equal(Store.CountResult, created.CustomerCount);

        await service.UpdateAsync(new ReadingBoundUpdateDto
            { Id = store.Source.Id, Title = "Edited", ZoneId = 17, FromReadingNumber = "0002", ToReadingNumber = "0005" },
            CancellationToken.None);
        Assert.Equal("Edited", store.Source.Title);
        Assert.False(store.Source.IsValid);
        Assert.Equal(Store.CountResult, store.Source.CustomerCount);
        Assert.Equal(new[] { (17, "0001", "0004"), (17, "0002", "0005") }, store.CountQueries);
    }

    [Fact]
    public async Task BoundCreationDoesNotPersistWhenCustomerCountFails()
    {
        Store store = new() { FailCountQuery = true };
        using ServiceProvider provider = CreateProvider(store);
        using IServiceScope scope = provider.CreateScope();
        IReadingBoundService service = scope.ServiceProvider.GetRequiredService<IReadingBoundService>();

        await Assert.ThrowsAsync<InvalidOperationException>(() => service.CreateAsync(new ReadingBoundCreateDto
            { ZoneId = 17, FromReadingNumber = "0001", ToReadingNumber = "0004" }, CancellationToken.None));
        Assert.Empty(store.CreatedBounds);
        Assert.Equal((17, "0001", "0004"), Assert.Single(store.CountQueries));
    }

    [Theory]
    [InlineData("create")]
    [InlineData("update")]
    [InlineData("delete")]
    [InlineData("move")]
    public async Task BlockChangesInvalidateEveryAffectedBound(string operation)
    {
        Store store = new();
        ReadingBlock block = NewBlock(store.Source, "0001", "0002");
        using ServiceProvider provider = CreateProvider(store);
        using IServiceScope scope = provider.CreateScope();
        IReadingBlockService service = scope.ServiceProvider.GetRequiredService<IReadingBlockService>();

        if (operation == "create")
        {
            await service.CreateAsync(new ReadingBlockCreateDto
                { ReadingBoundId = store.Source.Id, FromReadingNumber = "0001", ToReadingNumber = "0002" }, CancellationToken.None);
            Assert.Equal(Store.CountResult, Assert.Single(store.Blocks).CustomerCount);
        }
        else
        {
            store.Blocks.Add(block);
            if (operation == "delete")
            {
                await service.DeleteAsync(new ReadingBlockDeleteDto { Id = block.Id }, CancellationToken.None);
                Assert.Empty(store.Blocks);
            }
            else
            {
                int targetId = operation == "move" ? store.Destination.Id : store.Source.Id;
                await service.UpdateAsync(new ReadingBlockUpdateDto
                    { Id = block.Id, ReadingBoundId = targetId, FromReadingNumber = "0001", ToReadingNumber = "0002" },
                    CancellationToken.None);
                Assert.Equal(targetId, block.ReadingBoundId);
                Assert.Equal(Store.CountResult, block.CustomerCount);
            }
        }

        Assert.False(store.Source.IsValid);
        Assert.Equal(operation != "move", store.Destination.IsValid);
        if (operation == "delete")
            Assert.Empty(store.CountQueries);
        else
            Assert.Equal((17, "0001", "0002"), Assert.Single(store.CountQueries));
    }

    private static ReadingBlock NewBlock(ReadingBound bound, string from, string to) =>
        new() { Id = 1, ReadingBound = bound, ReadingBoundId = bound.Id, FromReadingNumber = from, ToReadingNumber = to, CustomerCount = 2 };

    private static ServiceProvider CreateProvider(Store store)
    {
        ServiceCollection services = new();
        services.AddLogging();
        services.AddLocationPoolApplicationInjections();
        services.AddSingleton<IReadingBoundQueryService>(store);
        services.AddSingleton<IReadingBoundCommandService>(store);
        services.AddSingleton<IReadingBlockQueryService>(store);
        services.AddSingleton<IReadingBlockCommandService>(store);
        services.AddSingleton<ICommonMemberQueryService>(store);
        return services.BuildServiceProvider();
    }

    private sealed class Store : IReadingBoundQueryService, IReadingBoundCommandService, IReadingBlockQueryService, IReadingBlockCommandService,
        ICommonMemberQueryService
    {
        public const int CountResult = 8;
        public ReadingBound Source { get; } = new() { Id = 1, ZoneId = 17, IsValid = true, FromReadingNumber = "0001", ToReadingNumber = "0004", CustomerCount = 4 };
        public ReadingBound Destination { get; } = new() { Id = 2, ZoneId = 17, IsValid = true };
        public List<ReadingBound> CreatedBounds { get; } = [];
        public List<ReadingBlock> Blocks { get; } = [];
        public List<(int ZoneId, string From, string To)> CountQueries { get; } = [];
        public bool FailCountQuery { get; init; }

        public Task<int> GetCountByFromToReadingNumber(int zoneId, string fromReadingNumber, string toReadingNumber)
        {
            CountQueries.Add((zoneId, fromReadingNumber, toReadingNumber));
            if (FailCountQuery)
                return Task.FromException<int>(new InvalidOperationException("Customer count query failed."));
            return Task.FromResult(CountResult);
        }

        public Task<ZoneIdAndCustomerNumber?> Get(string billId, bool hasException = true) => throw new NotSupportedException();
        public Task<IEnumerable<ZoneIdAndCustomerNumberAndBillId>> GetFromClient(ZoneIdsAndReadingNumber input, bool hasException) => throw new NotSupportedException();
        public Task<IEnumerable<ZoneIdAndCustomerNumberAndBillId>> Get(IEnumerable<string> billId, IDbConnection connection, IDbTransaction transction) => throw new NotSupportedException();
        public Task<MemberInfoGetDto?> Get(ZoneIdAndCustomerNumber input, bool hasException = true) => throw new NotSupportedException();
        public Task<IEnumerable<MemberInfoGetDto>> Get(IEnumerable<ZoneIdAndCustomerNumber> input, IDbConnection connection) => throw new NotSupportedException();
        public Task<CustomerInfoGetDto> GetMembersBedBesTavizInfo(int zoneId, int customerNumber) => throw new NotSupportedException();
        public Task<CustomerLastInfoGetDto?> GetMembersBedBesTavizFlatInfo(int zoneId, int customerNumber, bool hasException) => throw new NotSupportedException();
        public Task<IEnumerable<CustomerInfoByBillsAndChangeGetDto>> GetByFromToReadingNumber(int zoneId, string fromReadingNumber, string toReadingNumber) => throw new NotSupportedException();

        public Task<ReadingBound> Get(int id) => Task.FromResult(new[] { Source, Destination }.Single(bound => bound.Id == id));
        public Task<ReadingBlock> Get(short id) => Task.FromResult(Blocks.Single(block => block.Id == id));
        public Task<ICollection<ReadingBlock>> GetByBoundId(int id) =>
            Task.FromResult<ICollection<ReadingBlock>>(Blocks.Where(block => block.ReadingBoundId == id).ToList());
        public Task Add(ReadingBlock block) { Blocks.Add(block); return Task.CompletedTask; }
        public Task Remove(ReadingBlock block) { Blocks.Remove(block); return Task.CompletedTask; }
        public Task Add(ReadingBound bound) { CreatedBounds.Add(bound); return Task.CompletedTask; }
        public Task Remove(ReadingBound bound) => throw new NotSupportedException();
        public Task<ICollection<ReadingBound>> GetByZoneId(int id) => throw new NotSupportedException();
        Task<ICollection<ReadingBound>> IReadingBoundQueryService.Get() => throw new NotSupportedException();
        Task<ICollection<ReadingBlock>> IReadingBlockQueryService.Get() => throw new NotSupportedException();
        public Task<ICollection<ReadingBlock>> Get(IEnumerable<int> ids) => throw new NotSupportedException();
    }
}
