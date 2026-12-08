using System.Security.Claims;
using System.Text.Json;
using Aban360.Api.Controllers.V1.OldCalcPool.Processing;
using Aban360.OldCalcPool.Application.Features.Processing.Services;
using Aban360.OldCalcPool.Domain.Features.Processing.Dto.Commands;
using Aban360.UserPool.Domain.Constants;
using Hangfire;
using Hangfire.Common;
using Hangfire.States;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Infrastructure;
using Xunit;

public sealed class DiscountRepairControllerTests
{
    [Fact]
    public void RequiresAdminRole()
    {
        AuthorizeAttribute authorization = Assert.Single(typeof(DiscountRepairController)
            .GetCustomAttributes(typeof(AuthorizeAttribute), inherit: false).Cast<AuthorizeAttribute>());
        Assert.Equal(BaseRoles.Admin, authorization.Roles);
    }

    [Theory]
    [InlineData("1405/03/31", "1405/04/01", null)]
    [InlineData("1405/04/02", "1405/04/01", null)]
    [InlineData("1405/07/31", "1405/08/01", null)]
    [InlineData("1405/04/01", "1405/04/30", 0)]
    public async Task InvalidPreviewDoesNotCreateRunOrEnqueueJob(string from, string to, int? zoneId)
    {
        RepairStub repair = new();
        JobRecorder jobs = new();
        IActionResult result = await CreateController(repair, jobs).Preview(new(from, to, zoneId), CancellationToken.None);
        Assert.IsType<BadRequestObjectResult>(result);
        Assert.Null(repair.PreviewRequest);
        Assert.Empty(jobs.Enqueued);
    }

    [Fact]
    public async Task ValidPreviewCreatesRunForCurrentUserAndEnqueuesItsId()
    {
        RepairStub repair = new();
        JobRecorder jobs = new();
        DiscountRepairRequest request = new("1405/04/01", "1405/04/30", 131420);

        Assert.IsType<AcceptedResult>(await CreateController(repair, jobs).Preview(request, CancellationToken.None));

        Assert.Equal(request, repair.PreviewRequest);
        AssertJob(jobs, nameof(IDiscountRepairService.Preview), repair.Id, CancellationToken.None);
    }

    [Theory]
    [InlineData(null, false, 404, 0)]
    [InlineData("Pending", false, 409, 1)]
    [InlineData("Applied", false, 200, 1)]
    [InlineData("Applied", true, 202, 1)]
    [InlineData("Ready", true, 202, 1)]
    public async Task ApplyEnqueuesOnlyAfterApproval(string? status, bool approved, int statusCode, int approvalCalls)
    {
        RepairStub repair = new() { Status = status, ApproveResult = approved };
        JobRecorder jobs = new();
        IStatusCodeActionResult response = Assert.IsAssignableFrom<IStatusCodeActionResult>(await CreateController(repair, jobs)
            .Apply(repair.Id, CancellationToken.None));
        Assert.Equal(statusCode, response.StatusCode);
        Assert.Equal(approvalCalls, repair.ApprovalCalls);
        if (approved)
            AssertJob(jobs, nameof(IDiscountRepairService.Apply), repair.Id, CancellationToken.None);
        else
            Assert.Empty(jobs.Enqueued);
    }

    [Theory]
    [InlineData(null, "131420", 404)]
    [InlineData("Ready", "131420", 409)]
    [InlineData("Applied", "131421", 404)]
    [InlineData("Applied", "131420", 202)]
    [InlineData("ApplyIncomplete", null, 202)]
    public async Task RestoreRequiresAnOwnedRestorableRunAndKnownDatabase(string? status, string? database, int statusCode)
    {
        RepairStub repair = new() { Status = status };
        JobRecorder jobs = new();
        IStatusCodeActionResult response = Assert.IsAssignableFrom<IStatusCodeActionResult>(await CreateController(repair, jobs)
            .Restore(repair.Id, database, CancellationToken.None));
        Assert.Equal(statusCode, response.StatusCode);
        if (statusCode == 202)
            AssertJob(jobs, nameof(IDiscountRepairService.Restore), repair.Id, database, CancellationToken.None);
        else
            Assert.Empty(jobs.Enqueued);
    }

    [Theory]
    [InlineData(-1, 1, "Ready", 400)]
    [InlineData(0, 0, "Ready", 400)]
    [InlineData(0, 501, "Ready", 400)]
    [InlineData(5, 1, null, 404)]
    [InlineData(5, 1, "Ready", 200)]
    [InlineData(5, 2, "Ready", 200)]
    public async Task ItemsCheckOwnershipAndUseTheLastItemAsCursorForFullPages(
        long after, int take, string? status, int statusCode)
    {
        RepairStub repair = new() { Status = status };
        IStatusCodeActionResult response = Assert.IsAssignableFrom<IStatusCodeActionResult>(
            await CreateController(repair, new()).Items(repair.Id, CancellationToken.None, after, take, "131420"));
        Assert.Equal(statusCode, response.StatusCode);

        if (statusCode != 200)
        {
            Assert.Null(repair.ItemsRequest);
            return;
        }

        Assert.Equal((after, take, "131420"), repair.ItemsRequest!.Value);
        OkObjectResult ok = Assert.IsType<OkObjectResult>(response);
        JsonElement data = JsonSerializer.SerializeToElement(ok.Value, new JsonSerializerOptions(JsonSerializerDefaults.Web))
            .GetProperty("data");
        Assert.Equal(1, data.GetProperty("items").GetArrayLength());
        JsonElement nextAfter = data.GetProperty("nextAfter");
        if (take == 1)
            Assert.Equal(8, nextAfter.GetInt64());
        else
            Assert.Equal(JsonValueKind.Null, nextAfter.ValueKind);
    }

    private static DiscountRepairController CreateController(RepairStub repair, JobRecorder jobs) =>
        new(repair, jobs)
        {
            ControllerContext = new ControllerContext
            {
                HttpContext = new DefaultHttpContext
                {
                    User = new ClaimsPrincipal(new ClaimsIdentity(
                        [new Claim(ClaimTypes.UserData, repair.UserId.ToString())], "Test"))
                }
            }
        };

    private static void AssertJob(JobRecorder jobs, string method, params object?[] arguments)
    {
        Job job = Assert.Single(jobs.Enqueued);
        Assert.Equal(typeof(IDiscountRepairService), job.Type);
        Assert.Equal(method, job.Method.Name);
        Assert.Equal(arguments, job.Args.ToArray());
    }

    private sealed class JobRecorder : IBackgroundJobClient
    {
        public List<Job> Enqueued { get; } = [];

        public string Create(Job job, IState state)
        {
            Assert.IsType<EnqueuedState>(state);
            Enqueued.Add(job);
            return "job-id";
        }

        public bool ChangeState(string jobId, IState state, string expectedState) => throw new NotSupportedException();
    }

    private sealed class RepairStub : IDiscountRepairService
    {
        public Guid Id { get; } = Guid.NewGuid();
        public Guid UserId { get; } = Guid.NewGuid();
        public string? Status { get; init; }
        public bool ApproveResult { get; init; }
        public int ApprovalCalls { get; private set; }
        public DiscountRepairRequest? PreviewRequest { get; private set; }
        public (long After, int Take, string? Database)? ItemsRequest { get; private set; }

        public Task<Guid> CreatePreview(DiscountRepairRequest request, Guid userId, CancellationToken token)
        {
            Assert.Equal(UserId, userId);
            PreviewRequest = request;
            return Task.FromResult(Id);
        }

        public Task<DiscountRepairRun?> Find(Guid id, Guid userId, CancellationToken token)
        {
            Assert.Equal(Id, id);
            Assert.Equal(UserId, userId);
            return Task.FromResult<DiscountRepairRun?>(Status is null ? null :
                new(Id, UserId, "1405/04/01", "1405/04/30", 131420, Status));
        }

        public Task<bool> Approve(Guid id, Guid userId, CancellationToken token)
        {
            Assert.Equal(Id, id);
            Assert.Equal(UserId, userId);
            ApprovalCalls++;
            return Task.FromResult(ApproveResult);
        }

        public Task<IEnumerable<DiscountRepairSummary>> GetSummary(Guid id, CancellationToken token)
        {
            Assert.Equal(Id, id);
            return Task.FromResult<IEnumerable<DiscountRepairSummary>>([new("131420", "Ready", null, 1)]);
        }

        public Task<IReadOnlyList<DiscountRepairItem>> ReadItems(Guid id, long after, int take, string? database,
            CancellationToken token)
        {
            Assert.Equal(Id, id);
            ItemsRequest = (after, take, database);
            return Task.FromResult<IReadOnlyList<DiscountRepairItem>>(
                [new(8, "131420", 131420, 10, "111", "222", "1405/04/12", 100, null, null, "Skipped", null)]);
        }
        public Task Preview(Guid id, CancellationToken token) => throw new NotSupportedException();
        public Task Apply(Guid id, CancellationToken token) => throw new NotSupportedException();
        public Task Restore(Guid id, string? database, CancellationToken token) => throw new NotSupportedException();
    }
}
