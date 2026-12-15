using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Aban360.Api.Controllers.V1.UserPool.Ticketing;
using Aban360.Api.ExceptionHandlers;
using Aban360.Common.ApplicationUser;
using Aban360.Common.Exceptions;
using Aban360.UserPool.Application.Extensions;
using Aban360.UserPool.Application.Features.Ticketing.Services;
using Aban360.UserPool.Domain.Features.Ticketing.Dto.Commands;
using Aban360.UserPool.Domain.Features.Ticketing.Entities;
using Aban360.UserPool.Persistence.Contexts.Implementation;
using Aban360.UserPool.Persistence.Extensions;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.ApplicationParts;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

public sealed class TicketFaqTests
{
    [Fact]
    public void FaqUsesTheSameUserPoolSchemaAndTableAsTicketing()
    {
        DbContextOptions<UserPoolContext> options = new DbContextOptionsBuilder<UserPoolContext>()
            .UseSqlServer("Server=localhost;Database=FaqModelTest;Integrated Security=true;TrustServerCertificate=true").Options;
        using UserPoolContext context = new(options);
        Microsoft.EntityFrameworkCore.Metadata.IEntityType ticket = context.Model.FindEntityType(typeof(Ticket))!;
        Microsoft.EntityFrameworkCore.Metadata.IEntityType faq = context.Model.FindEntityType(typeof(TicketFaq))!;
        Assert.Equal("UserPool", ticket.GetSchema());
        Assert.Equal(ticket.GetSchema(), faq.GetSchema());
        Assert.Equal("TicketFaq", faq.GetTableName());
        Assert.Equal(500, faq.FindProperty(nameof(TicketFaq.Question))!.GetMaxLength());
        Assert.Equal("nvarchar(max)", faq.FindProperty(nameof(TicketFaq.Answer))!.GetColumnType());
        Assert.Equal(2, faq.GetForeignKeys().Count());
        // False must be written explicitly rather than replaced with an EF default of true.
        Assert.Equal(Microsoft.EntityFrameworkCore.Metadata.ValueGenerated.Never,
            faq.FindProperty(nameof(TicketFaq.IsActive))!.ValueGenerated);
    }

    [Fact]
    public async Task AdminCrudAndAuthenticatedActiveListRespectPermissionsAndSoftDeletion()
    {
        WebApplicationBuilder builder = WebApplication.CreateBuilder(new WebApplicationOptions { EnvironmentName = "Testing" });
        builder.Logging.ClearProviders();
        builder.WebHost.UseTestServer();
        string databaseName = Guid.NewGuid().ToString();
        builder.Services.AddDbContext<UserPoolContext>(options => options.UseInMemoryDatabase(databaseName));
        builder.Services.AddUserPoolPersistenceInjections();
        builder.Services.AddUserPoolApplicationInjections();
        builder.Services.AddControllers().AddApplicationPart(typeof(TicketFaqController).Assembly)
            .ConfigureApplicationPartManager(manager => manager.FeatureProviders.Add(new TicketControllerSelection([typeof(TicketFaqController)])));
        builder.Services.AddAuthentication("TicketingSmoke")
            .AddScheme<AuthenticationSchemeOptions, TicketingSmokeAuthenticationHandler>("TicketingSmoke", _ => { });
        builder.Services.AddAuthorization();
        builder.Services.AddExceptionHandler<GlobalExceptionHandler>();
        builder.Services.AddProblemDetails();

        await using WebApplication app = builder.Build();
        app.UseExceptionHandler();
        app.UseAuthentication();
        app.UseAuthorization();
        app.MapControllers();
        await app.StartAsync();

        using HttpClient client = app.GetTestClient();
        const string prefix = "/v1/ticket-faq";
        Guid admin = Guid.NewGuid(), normal = Guid.NewGuid();
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync(prefix + "/list")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.PostAsJsonAsync(prefix + "/create", Input("Anonymous", 0))).StatusCode);

        ActAs(admin, isAdmin: true);
        int visible = (await Data(await client.PostAsJsonAsync(prefix + "/create", Input("Visible", 20)))).GetInt32();
        int first = (await Data(await client.PostAsJsonAsync(prefix + "/create", Input("First", 10)))).GetInt32();
        int hidden = (await Data(await client.PostAsJsonAsync(prefix + "/create", Input("Hidden", 0, false)))).GetInt32();
        Assert.True(visible > 0 && first > 0 && hidden > 0);
        Assert.Equal(new[] { hidden, first, visible }, Ids(await Data(await client.GetAsync(prefix + "/admin/list"))));
        Assert.False((await Data(await client.GetAsync(prefix + $"/admin/read/{hidden}"))).GetProperty("isActive").GetBoolean());
        Assert.Equal(HttpStatusCode.BadRequest, (await client.PostAsJsonAsync(prefix + "/create", Input("  ", 0))).StatusCode);

        ActAs(normal, isAdmin: false);
        Assert.Equal(new[] { first, visible }, Ids(await Data(await client.GetAsync(prefix + "/list"))));
        Assert.Equal(HttpStatusCode.Forbidden, (await client.GetAsync(prefix + "/admin/list")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await client.GetAsync(prefix + $"/admin/read/{hidden}")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await client.PostAsJsonAsync(prefix + "/create", Input("Unauthorized", 0))).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await client.PostAsJsonAsync(prefix + $"/update/{visible}", Input("Unauthorized", 0))).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await client.DeleteAsync(prefix + $"/delete/{visible}")).StatusCode);

        using (IServiceScope scope = app.Services.CreateScope())
        {
            ITicketFaqService service = scope.ServiceProvider.GetRequiredService<ITicketFaqService>();
            IAppUser user = new AppUserManual { IsAdmin = false };
            await Assert.ThrowsAsync<CustomValidationException>(() => service.GetManagementListAsync(user, default));
            await Assert.ThrowsAsync<CustomValidationException>(() => service.CreateAsync(Input("Unauthorized", 0), user, default));
        }

        ActAs(admin, isAdmin: true);
        await Data(await client.PostAsJsonAsync(prefix + $"/update/{hidden}", Input("Published", 5)));
        await Data(await client.PostAsJsonAsync(prefix + $"/update/{first}", Input("Unpublished", 10, false)));
        await Data(await client.DeleteAsync(prefix + $"/delete/{visible}"));
        Assert.Equal(new[] { hidden, first }, Ids(await Data(await client.GetAsync(prefix + "/admin/list"))));
        Assert.Equal(HttpStatusCode.BadRequest, (await client.GetAsync(prefix + $"/admin/read/{visible}")).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await client.PostAsJsonAsync(prefix + $"/update/{visible}", Input("Deleted", 0))).StatusCode);

        ActAs(normal, isAdmin: false);
        JsonElement published = Assert.Single((await Data(await client.GetAsync(prefix + "/list"))).EnumerateArray());
        Assert.Equal(hidden, published.GetProperty("id").GetInt32());
        Assert.Equal("Published", published.GetProperty("question").GetString());
        Assert.Equal("Answer", published.GetProperty("answer").GetString());
        Assert.False(published.TryGetProperty("createdByUserId", out _));

        using (IServiceScope scope = app.Services.CreateScope())
        {
            UserPoolContext context = scope.ServiceProvider.GetRequiredService<UserPoolContext>();
            TicketFaq deleted = await context.TicketFaqs.SingleAsync(faq => faq.Id == visible);
            Assert.NotNull(deleted.DeletedAt);
            Assert.False(deleted.IsActive);
            Assert.Equal(admin, deleted.CreatedByUserId);
            Assert.Equal(admin, deleted.UpdatedByUserId);
            Assert.Equal(3, await context.TicketFaqs.CountAsync());
            Assert.Empty(await context.Tickets.ToListAsync());
        }
        await app.StopAsync();

        void ActAs(Guid userId, bool isAdmin)
        {
            client.DefaultRequestHeaders.Remove("X-Test-User");
            client.DefaultRequestHeaders.Remove("X-Test-Admin");
            client.DefaultRequestHeaders.Add("X-Test-User", userId.ToString());
            if (isAdmin)
                client.DefaultRequestHeaders.Add("X-Test-Admin", "true");
        }
    }

    private static TicketFaqSaveDto Input(string question, int order, bool active = true)
        => new() { Question = question, Answer = "Answer", SortOrder = order, IsActive = active };

    private static int[] Ids(JsonElement data) => data.EnumerateArray().Select(item => item.GetProperty("id").GetInt32()).ToArray();

    private static async Task<JsonElement> Data(HttpResponseMessage response)
    {
        string text = await response.Content.ReadAsStringAsync();
        Assert.True(response.IsSuccessStatusCode, $"{response.StatusCode}: {text}");
        using JsonDocument document = JsonDocument.Parse(text);
        Assert.True(document.RootElement.GetProperty("success").GetBoolean());
        return document.RootElement.GetProperty("data").Clone();
    }
}
