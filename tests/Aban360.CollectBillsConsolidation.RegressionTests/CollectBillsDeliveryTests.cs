using Aban360.Common.Exceptions;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc.Routing;
using Aban360.Api.Controllers.V1.CalculationPool.CollectBills;
using Microsoft.AspNetCore.Mvc;
using DNTPersianUtils.Core;
using System.IO.Compression;
using System.Net;
using System.Net.Http.Headers;
using System.Reflection;
using Aban360.CalculationPool.Application.Features.CollectBills.Services;
using Aban360.CalculationPool.Domain.Constants;
using Aban360.CalculationPool.Domain.Features.Bill.Dtos.Commands;
using Aban360.CalculationPool.Domain.Features.Bill.Dtos.Queries;
using Aban360.CalculationPool.Domain.Features.Bill.Entities;
using Aban360.CalculationPool.Domain.Features.CollectBills.Inputs;
using Aban360.CalculationPool.Domain.Features.CollectBills.Outputs;
using Aban360.CalculationPool.Infrastructure.Providers.CollectBills.Contracts;
using Aban360.CalculationPool.Persistence.Features.Bill.Commands.Implementations;
using Aban360.CalculationPool.Persistence.Features.Bill.Queries.Contracts;
using Aban360.Common.Authentication;
using Hangfire;
using Hangfire.Common;
using Hangfire.States;
using Microsoft.Extensions.Options;
using Xunit;

public sealed class CollectBillsDeliveryTests : IDisposable
{
    private readonly string _folder = Path.Combine(Path.GetTempPath(), "Aban360-Delivery-" + Guid.NewGuid().ToString("N"));
    private readonly List<(Job Job, IState State)> _jobs = new();
    private readonly List<CollectBillsDataDto> _rows = new();
    private readonly FakeStore _store = new();
    private readonly CollectBillsApplicationService _service;
    private readonly Guid _group = Guid.NewGuid();
    private int _uploads;
    private int _assignments;
    private int _confirmations;
    private bool _failEnqueue;
    private CollectBillsUploadInputDto? _uploaded;
    private CollectBillsAssignUploadedFileInputDto? _assigned;
    private Func<CollectBillsOutputDto<CollectBillsUploadOutputDto>> _upload = () => Success(new CollectBillsUploadOutputDto("123"));
    private CollectBillsOutputDto<CollectBillsAssignUploadedFileOutputDto> _assignment = Success(new CollectBillsAssignUploadedFileOutputDto());
    private CollectBillsOutputDto<CollectBillsConfirmFileOutputDto> _confirmation = Success(new CollectBillsConfirmFileOutputDto());
    private static CollectBillsOutputDto<T> Success<T>(T result) => new() { Code = 200, IsSuccess = true, Result = result };

    public CollectBillsDeliveryTests()
    {
        IBackgroundJobClient jobs = CollectBillsProbe.Make<IBackgroundJobClient>((method, args) =>
        {
            Assert.Equal("Create", method.Name);
            if (_failEnqueue) throw new IOException("queue unavailable");
            _jobs.Add(((Job)args![0]!, (IState)args[1]!));
            return "1";
        });
        ICollectBillsQueryService query = CollectBillsProbe.Make<ICollectBillsQueryService>((_, args) => Task.FromResult<IEnumerable<CollectBillsDataDto>>(_rows));
        ICollectBillsService remote = CollectBillsProbe.Make<ICollectBillsService>((method, args) =>
        {
            switch (method.Name)
            {
                case "Upload": _uploads++; _uploaded = (CollectBillsUploadInputDto)args![0]!; return Task.FromResult(_upload());
                case "AssignUploadedFile": _assignments++; _assigned = (CollectBillsAssignUploadedFileInputDto)args![0]!; return Task.FromResult(_assignment);
                case "ConfirmFileBills": _confirmations++; return Task.FromResult(_confirmation);
                default: throw new InvalidOperationException(method.Name);
            }
        });
        ICollectBillsDetailQueryService details = CollectBillsProbe.Make<ICollectBillsDetailQueryService>((m, _) => throw new InvalidOperationException(m.Name));
        _service = new(jobs, query, remote, details, _store, Options.Create(new CollectBillsOptions { FolderPath = _folder, CityCode = "test-city" }));
    }

    [Fact]
    public async Task ManualEndpointsQueueSeparateDaysAndDoNotSendSynchronously()
    {
        CollectBillsController controller = new(_service);
        DateTime before = DateTime.Today;
        Assert.IsType<OkResult>(await controller.SendFile(default));
#pragma warning disable CS0618 // The legacy date-offset endpoint must still work.
        Assert.IsType<OkResult>(await controller.SendFileByDay(-3, default));
#pragma warning restore CS0618
        DateTime after = DateTime.Today;
        Assert.Equal(2, _jobs.Count);
        Assert.All(_jobs, job => Assert.Equal("CreateFile", job.Job.Method.Name));
        Assert.Contains((string)_jobs[0].Job.Args[1], new[] { before.AddDays(-1).ToShortPersianDateString(), after.AddDays(-1).ToShortPersianDateString() });
        Assert.Contains((string)_jobs[1].Job.Args[1], new[] { before.AddDays(-3).ToShortPersianDateString(), after.AddDays(-3).ToShortPersianDateString() });
        Assert.NotEqual(_jobs[0].Job.Args[0], _jobs[1].Job.Args[0]);
        Assert.Equal(0, _uploads);
        Assert.Equal(0, _confirmations);
    }

    [Fact]
    public async Task ManualYesterdayAndScheduledInitializationShareTheSameClaim()
    {
        CollectBillsController controller = new(_service);
        await controller.SendFile(default);
        DateTime date = Aban360.Common.Timing.ConvertDate.JalaliToDateTime((string)_jobs[0].Job.Args[1], true)!.Value;
        await Assert.ThrowsAsync<IdempotentOperationInProgressException>(() => _service.Initialize(date, default));
        Assert.Single(_jobs);
        Assert.Equal(0, _uploads);
    }

    [Fact]
    public async Task ManualRetryAfterQueueFailureCanRecoverBeforeAnyUpload()
    {
        CollectBillsController controller = new(_service);
        _failEnqueue = true;
#pragma warning disable CS0618
        await Assert.ThrowsAsync<IOException>(() => controller.SendFileByDay(-5, default));
        _failEnqueue = false;
        Assert.IsType<OkResult>(await controller.SendFileByDay(-5, default));
#pragma warning restore CS0618
        Assert.Single(_jobs);
        Assert.Equal(0, _uploads);
        Assert.Equal(2, _store.Completed.Count);
    }

    [Fact]
    public async Task EntirePipelinePreservesDatesFileAndDelay()
    {
        _rows.Add(new() { Row = "a;b\r\nc" });
        await _service.Initialize(new DateTime(2026, 3, 21), default);
        Job create = Assert.Single(_jobs).Job;
        Assert.Equal("CreateFile", create.Method.Name);
        Guid grouping = (Guid)create.Args[0];
        string date = (string)create.Args[1];
        await _service.CreateFile(grouping, date);
        Job upload = _jobs[1].Job;
        string name = (string)upload.Args[1];
        Assert.Equal("Upload", upload.Method.Name);
        using (ZipArchive zip = ZipFile.OpenRead(Path.Combine(_folder, name)))
        using (StreamReader reader = new(Assert.Single(zip.Entries).Open()))
            Assert.Equal("a;bc" + Environment.NewLine, await reader.ReadToEndAsync());
        Assert.Single(Directory.GetFiles(_folder));
        await _service.Upload(grouping, name, date);
        Assert.Equal(File.ReadAllBytes(Path.Combine(_folder, name)), Convert.FromBase64String(_uploaded!.Base64String));
        Assert.Equal("test-city", _uploaded.CityCode);
        Job assign = _jobs[2].Job;
        Assert.Equal("123", assign.Args[1]);
        await _service.SetFileDetail(grouping, "123", name, date);
        Assert.Equal(date[..4], _assigned!.FileYear);
        Assert.Equal(int.Parse(date.Substring(5, 2)).ToString(), _assigned.FileCycle);
        Assert.IsType<ScheduledState>(_jobs[3].State);
        Assert.InRange(((ScheduledState)_jobs[3].State).EnqueueAt - DateTime.UtcNow, TimeSpan.FromMinutes(29), TimeSpan.FromMinutes(31));
        await _service.Confirm(grouping, "123", name);
        Assert.Equal((1, 1, 1), (_uploads, _assignments, _confirmations));
        Assert.Equal(5, _store.Completed.Count);
        Assert.Equal(name, _store.Completed.Last().Value.FileName);
    }

    [Fact]
    public async Task SameDayAndSameStepCannotBeRepeated()
    {
        DateTime date = new(2026, 3, 22);
        await _service.Initialize(date, default);
        await Assert.ThrowsAsync<IdempotentOperationInProgressException>(() => _service.Initialize(date.AddHours(12), default));
        Assert.Single(_jobs);
        string name = await Zip();
        await _service.Upload(_group, name, "1405/01/01");
        await Assert.ThrowsAsync<IdempotentOperationInProgressException>(() => _service.Upload(_group, name, "1405/01/01"));
        Assert.Equal(1, _uploads);
    }

    [Fact]
    public async Task EmptyExportDoesNotUpload()
    {
        await _service.CreateFile(_group, "1405/01/01");
        Assert.Empty(_jobs);
        Assert.Single(_store.Completed);
        Assert.False(Directory.Exists(_folder));
    }

    [Theory]
    [InlineData(403, true, "123")]
    [InlineData(200, false, "123")]
    [InlineData(200, true, "")]
    [InlineData(200, true, null)]
    public async Task RejectedOrIncompleteUploadFailsWithoutAdvancing(int code, bool success, string? fileId)
    {
        _upload = () => new() { Code = code, IsSuccess = success, Result = fileId is null ? null : new(fileId) };
        string name = await Zip();
        await Assert.ThrowsAsync<InvalidOperationException>(() => _service.Upload(_group, name, "1405/01/01"));
        Assert.Empty(_jobs);
        Assert.Equal(name, Assert.Single(_store.Completed).Value.FileName);
    }

    [Fact]
    public async Task AmbiguousNetworkFailureCannotSendAgain()
    {
        _upload = () => throw new HttpRequestException("connection lost after sending");
        string name = await Zip();
        await Assert.ThrowsAsync<HttpRequestException>(() => _service.Upload(_group, name, "1405/01/01"));
        await Assert.ThrowsAsync<IdempotentOperationInProgressException>(() => _service.Upload(_group, name, "1405/01/01"));
        Assert.Equal(1, _uploads);
        Assert.Empty(_jobs);
    }

    [Fact]
    public async Task QueueFailureAfterUploadPreservesRemoteFileIdAndPreventsRepeat()
    {
        _failEnqueue = true;
        string name = await Zip();
        await Assert.ThrowsAsync<IOException>(() => _service.Upload(_group, name, "1405/01/01"));
        Assert.Contains("123", Assert.Single(_store.Completed).Value.Description);
        await Assert.ThrowsAsync<IdempotentOperationInProgressException>(() => _service.Upload(_group, name, "1405/01/01"));
        Assert.Equal(1, _uploads);
    }

    [Fact]
    public async Task AssignmentAndConfirmationFailuresAreVisible()
    {
        _assignment.Code = 403;
        await Assert.ThrowsAsync<InvalidOperationException>(() => _service.SetFileDetail(_group, "123", "file.zip", "1405/01/01"));
        Assert.Empty(_jobs);
        _confirmation.Code = 400;
        await Assert.ThrowsAsync<InvalidOperationException>(() => _service.Confirm(_group, "123", "file.zip"));
        Assert.Equal(2, _store.Completed.Count);
    }

    [Fact]
    public async Task ParallelZipCreationDoesNotOverwriteFiles()
    {
        string[] names = await Task.WhenAll(Enumerable.Range(0, 12).Select(_ => Zip()));
        Assert.Equal(12, names.Distinct().Count());
        Assert.Equal(12, Directory.GetFiles(_folder).Length);
    }

    [Fact]
    public async Task BlankRowFailsWithoutPublishingPartialArchive()
    {
        _rows.Add(new() { Row = "valid" });
        _rows.Add(new() { Row = "\r\n" });
        await Assert.ThrowsAsync<InvalidOperationException>(() => _service.CreateFile(_group, "1405/01/01"));
        Assert.Empty(_jobs);
        Assert.Empty(Directory.GetFiles(_folder));
    }

    [Theory]
    [InlineData("../secret.zip")]
    [InlineData("..\\secret.zip")]
    [InlineData("file.txt")]
    [InlineData("C:\\secret.zip")]
    [InlineData("file.zip:stream")]
    public void DownloadRejectsUnsafeNames(string name) => Assert.ThrowsAny<Exception>(() => _service.CollectBillsDetailFileDownloadAsync(name, default));

    [Fact]
    public async Task CancellationBeforeStartDoesNotCreateStep()
    {
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => _service.Initialize(null, new CancellationToken(true)));
        Assert.Empty(_store.Completed);
        Assert.Empty(_jobs);
    }

    [Fact]
    public async Task EmptyExportCanBeRetriedAndThenUploadClaimBlocksAllResends()
    {
        DateTime day = new(2026, 3, 21);
        await _service.Initialize(day, default);
        Guid group = (Guid)_jobs[0].Job.Args[0];
        string date = (string)_jobs[0].Job.Args[1];
        await _service.CreateFile(group, date);
        await _service.Initialize(day, default);
        _rows.Add(new() { Row = "bill" });
        await _service.CreateFile(group, date);
        string name = (string)_jobs.Last().Job.Args[1];
        await _service.Upload(group, name, date);
        await Assert.ThrowsAsync<IdempotentOperationInProgressException>(() => _service.Initialize(day, default));
        Assert.Equal(1, _uploads);
    }

    [Fact]
    public async Task FailedZipCreationCanRecoverAndStaleUploadCannotSend()
    {
        DateTime day = new(2026, 3, 21);
        await _service.Initialize(day, default);
        Guid group = (Guid)_jobs[0].Job.Args[0];
        string date = (string)_jobs[0].Job.Args[1];
        _rows.Add(new() { Row = "bill" });
        _failEnqueue = true;
        await Assert.ThrowsAsync<IOException>(() => _service.CreateFile(group, date));
        string oldFile = Assert.Single(Directory.GetFiles(_folder));
        _failEnqueue = false;
        await _service.Initialize(day, default);
        await _service.CreateFile(group, date);
        string newFile = (string)_jobs.Last().Job.Args[1];
        await Assert.ThrowsAsync<IdempotentOperationInProgressException>(() => _service.Upload(group, Path.GetFileName(oldFile), date));
        await _service.Upload(group, newFile, date);
        Assert.Equal(1, _uploads);
    }

    [Fact]
    public async Task RangeReturnsPerDateConflictAndQueuedAcrossYearBoundary()
    {
        CollectBillsController controller = new(_service);
        await _service.Initialize(CollectBillsDate.Parse("1405/01/01"), default);
        OkObjectResult result = Assert.IsType<OkObjectResult>(await controller.SendFileByDate(new("1404/12/29", "1405/01/02"), NullLogger<CollectBillsController>.Instance, default));
        string json = System.Text.Json.JsonSerializer.Serialize(result.Value);
        Assert.Contains("1404/12/29", json);
        Assert.Contains("1405/01/02", json);
        Assert.Contains("conflict", json);
        Assert.Equal(3, _jobs.Count);
    }

    [Theory]
    [InlineData("1405/01/02", "1405/01/01")]
    [InlineData("1405/01/01", "1405/02/02")]
    [InlineData("1405/13/01", "1405/01/01")]
    [InlineData("1500/01/01", "1500/01/02")]
    public async Task InvalidRangesQueueNothing(string from, string to)
    {
        CollectBillsController controller = new(_service);
        await Assert.ThrowsAsync<InvalidBillCommandException>(() => controller.SendFileByDate(new(from, to), NullLogger<CollectBillsController>.Instance, default));
        Assert.Empty(_jobs);
    }

    [Theory]
    [InlineData(1)]
    [InlineData(int.MinValue)]
    public async Task InvalidOffsetQueuesNothing(int day)
    {
        CollectBillsController controller = new(_service);
#pragma warning disable CS0618
        await Assert.ThrowsAsync<InvalidBillCommandException>(() => controller.SendFileByDay(day, default));
#pragma warning restore CS0618
        Assert.Empty(_jobs);
    }

    [Theory]
    [InlineData("SendFile")]
    [InlineData("SendFileByDay")]
    [InlineData("SendFileByDate")]
    public void SendingRequiresPostAndAuthenticationWithoutSpecificRoles(string name)
    {
        MethodInfo method = typeof(CollectBillsController).GetMethod(name)!;
        Assert.Equal(new[] { "POST" }, method.GetCustomAttributes<HttpMethodAttribute>().SelectMany(a => a.HttpMethods).ToArray());
        Assert.Empty(method.GetCustomAttributes<AuthorizeAttribute>());
        AuthorizeAttribute authorization = Assert.Single(typeof(CollectBillsController).GetCustomAttributes<AuthorizeAttribute>(true));
        Assert.True(string.IsNullOrEmpty(authorization.Roles));
        Assert.True(string.IsNullOrEmpty(authorization.Policy));
        Assert.False(method.IsDefined(typeof(AllowAnonymousAttribute), true));
        Assert.False(typeof(CollectBillsController).IsDefined(typeof(AllowAnonymousAttribute), true));
    }

    private async Task<string> Zip() => (await _service.CreateZip(new[] { "row" }, "1405/01/01", "1405/01/01")).FileName;
    public void Dispose() { if (Directory.Exists(_folder)) { foreach (string file in Directory.GetFiles(_folder)) File.Delete(file); Directory.Delete(_folder); } }

    private sealed class FakeStore : ICollectBillsStepStore
    {
        private readonly List<CollectBillsDetailInsertDto> _started = new();
        public Dictionary<int, CollectBillsDetailUpdateDto> Completed { get; } = new();
        public Task<int> StartAsync(CollectBillsDetailInsertDto step, CancellationToken cancellationToken = default)
        {
            cancellationToken.ThrowIfCancellationRequested();
            List<CollectBillsStepClaim> claims = _started.Select((s, i) => (Step: s, Id: i + 1))
                .Where(x => x.Step.GroupingId == step.GroupingId)
                .Select(x => new CollectBillsStepClaim(x.Id, x.Step.StepId, Completed.GetValueOrDefault(x.Id)?.FinishDateTime,
                    Completed.GetValueOrDefault(x.Id)?.Description ?? x.Step.Description, Completed.GetValueOrDefault(x.Id)?.FileName ?? x.Step.FileName)).ToList();
            if (!CollectBillsStepClaimPolicy.CanStart(step, claims)) throw new IdempotentOperationInProgressException("duplicate");
            _started.Add(step);
            return Task.FromResult(_started.Count);
        }
        public Task FinishAsync(CollectBillsDetailUpdateDto step) { Completed[step.Id] = step; return Task.CompletedTask; }
    }
}



