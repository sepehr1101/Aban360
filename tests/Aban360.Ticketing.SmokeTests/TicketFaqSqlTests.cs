using Aban360.Common.ApplicationUser;
using Aban360.UserPool.Application.Extensions;
using Aban360.UserPool.Application.Features.Ticketing.Services;
using Aban360.UserPool.Domain.Features.Ticketing.Dto.Commands;
using Aban360.UserPool.Domain.Features.Ticketing.Entities;
using Aban360.UserPool.Persistence.Contexts.Implementation;
using Aban360.UserPool.Persistence.Contexts.UnitOfWork;
using Aban360.UserPool.Persistence.Extensions;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

public sealed class TicketFaqSqlTests
{
    [TicketFaqSqlFact]
    public async Task ManualScriptIsRepeatableAndSupportsFaqCrudWithExistingUserPoolTables()
    {
        string database = "Aban360TicketFaqTest_" + Guid.NewGuid().ToString("N");
        SqlConnectionStringBuilder server = new(Environment.GetEnvironmentVariable(TicketFaqSqlFactAttribute.ConnectionVariable)!)
        {
            InitialCatalog = "master",
            Pooling = false
        };
        await using SqlConnection master = new(server.ConnectionString);
        await master.OpenAsync();
        await using (SqlCommand create = new($"CREATE DATABASE [{database}];", master))
            await create.ExecuteNonQueryAsync();

        try
        {
            SqlConnectionStringBuilder target = new(server.ConnectionString) { InitialCatalog = database };
            await using SqlConnection connection = new(target.ConnectionString);
            await connection.OpenAsync();
            string script = await File.ReadAllTextAsync(Path.Combine(AppContext.BaseDirectory, "Sql", "001_TicketFaq.sql"));
            await using (SqlCommand wrongDatabase = new(script, connection))
            {
                SqlException exception = await Assert.ThrowsAsync<SqlException>(() => wrongDatabase.ExecuteNonQueryAsync());
                Assert.Equal(51040, exception.Number);
            }

            AppUserManual admin = new() { IsAdmin = true };
            await using (SqlCommand seed = new("""
                EXEC(N'CREATE SCHEMA [UserPool]');
                CREATE TABLE [UserPool].[User] ([Id] uniqueidentifier PRIMARY KEY);
                CREATE TABLE [UserPool].[Ticket] ([Id] bigint PRIMARY KEY);
                INSERT [UserPool].[User] VALUES (@userId);
                INSERT [UserPool].[Ticket] VALUES (42);
                """, connection))
            {
                seed.Parameters.AddWithValue("@userId", admin.UserId);
                await seed.ExecuteNonQueryAsync();
            }
            await using (SqlCommand install = new(script, connection))
            {
                await install.ExecuteNonQueryAsync();
                await install.ExecuteNonQueryAsync();
            }

            ServiceCollection services = new();
            services.AddDbContext<UserPoolContext>(options => options.UseSqlServer(target.ConnectionString));
            services.AddUserPoolPersistenceInjections();
            services.AddUserPoolApplicationInjections();
            await using ServiceProvider provider = services.BuildServiceProvider();
            await using AsyncServiceScope scope = provider.CreateAsyncScope();
            ITicketFaqService faqService = scope.ServiceProvider.GetRequiredService<ITicketFaqService>();
            IUnitOfWork uow = scope.ServiceProvider.GetRequiredService<IUnitOfWork>();
            TicketFaqSaveDto input = new() { Question = "Question", Answer = "Answer", IsActive = false };
            TicketFaq faq = await faqService.CreateAsync(input, admin, default);
            await uow.SaveChangesAsync();
            Assert.True(faq.Id > 0);
            Assert.Empty(await faqService.GetActiveAsync(admin, default));
            Assert.False(Assert.Single(await faqService.GetManagementListAsync(admin, default)).IsActive);

            input.IsActive = true;
            await faqService.UpdateAsync(faq.Id, input, admin, default);
            await uow.SaveChangesAsync();
            Assert.Equal(faq.Id, Assert.Single(await faqService.GetActiveAsync(admin, default)).Id);
            await faqService.DeleteAsync(faq.Id, admin, default);
            await uow.SaveChangesAsync();
            Assert.Empty(await faqService.GetManagementListAsync(admin, default));
            await using SqlCommand verify = new("""
                SELECT COUNT(*) FROM [UserPool].[TicketFaq] WHERE DeletedAt IS NOT NULL AND IsActive=0;
                """, connection);
            Assert.Equal(1, (int)(await verify.ExecuteScalarAsync())!);
            await using SqlCommand ticket = new("SELECT COUNT(*) FROM [UserPool].[Ticket] WHERE Id = 42;", connection);
            Assert.Equal(1, (int)(await ticket.ExecuteScalarAsync())!);
        }
        finally
        {
            await using SqlCommand drop = new($"DROP DATABASE [{database}];", master);
            await drop.ExecuteNonQueryAsync();
        }
    }
}

public sealed class TicketFaqSqlFactAttribute : FactAttribute
{
    public const string ConnectionVariable = "ABAN360_USERPOOL_TEST_SQL";

    public TicketFaqSqlFactAttribute()
    {
        if (string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable(ConnectionVariable)))
            Skip = $"Set {ConnectionVariable} to a dedicated disposable SQL Server.";
    }
}
