using System.Reflection;
using Aban360.UserPool.Application.Features.Auth.Handlers.Commands.Update.Contracts;
using Aban360.UserPool.Application.Features.Auth.Services;
using Aban360.UserPool.Domain.Features.Auth.Entities;
using Aban360.UserPool.Persistence.Contexts.Implementation;
using Hangfire.Common;
using Xunit;
using TicketingMigration = Aban360.UserPool.Persistence.Migrations.Ticketing;

namespace Aban360.UserPool.Tests;

public sealed class UserPoolAssemblyTests
{
    [Fact]
    public void ApplicationDomainPersistenceAndMigrationsShareOneAssemblyAndSeedScriptsArePublished()
    {
        Assembly module = typeof(IUserRoleMembershipService).Assembly;
        Assert.Equal("Aban360.UserPool", module.GetName().Name);
        Assert.Same(module, typeof(User).Assembly);
        Assert.Same(module, typeof(UserPoolContext).Assembly);
        Assert.Same(module, typeof(TicketingMigration).Assembly);
        Assembly[] hosts = [typeof(Aban360.Api.Controllers.V1.BaseController).Assembly,
            typeof(Aban360.BrdigeApi.Controllers.V1.BaseController).Assembly];
        foreach (Assembly host in hosts)
        {
            AssemblyName[] dependencies = host.GetReferencedAssemblies();
            Assert.Contains(dependencies, dependency => dependency.Name == module.GetName().Name);
            Assert.DoesNotContain(dependencies, dependency => dependency.Name?.StartsWith("Aban360.UserPool.", StringComparison.Ordinal) == true);
        }
        Assert.True(File.Exists(Path.Combine(AppContext.BaseDirectory, "DbSeeder", "DataScript", "AccessTree.sql")));
        Assert.True(File.Exists(Path.Combine(AppContext.BaseDirectory, "DbSeeder", "DataScript", "AccessTree-1404_02_20.sql")));
    }

    [Theory]
    [InlineData(typeof(IUpdateUsersInRoleHandler), "Handle")]
    [InlineData(typeof(IUserRoleMembershipService), "UpdateUsersInRoleAsync")]
    public void AlreadyQueuedRoleJobsStillResolveTheirOriginalMethod(Type contract, string method)
    {
        string storedName = $"{contract.FullName}, Aban360.UserPool.Application";
        Type resolved = TypeHelper.DefaultTypeResolver(UserPoolAssemblyNames.MapLegacyTypeName(storedName));
        Assert.Same(contract, resolved);
        Job job = new(resolved, resolved.GetMethod(method, [typeof(int), typeof(CancellationToken)])!,
            [17, CancellationToken.None]);
        Assert.Equal(method, job.Method.Name);
        Assert.Equal(17, job.Args[0]);
    }

    [Fact]
    public void NestedLegacyTypesResolveThroughHangfireAndOtherAssembliesAreUnchanged()
    {
        string storedName = typeof(List<User>).AssemblyQualifiedName!
            .Replace(", Aban360.UserPool,", ", Aban360.UserPool.Domain,", StringComparison.Ordinal);
        Assert.Same(typeof(List<User>), TypeHelper.DefaultTypeResolver(UserPoolAssemblyNames.MapLegacyTypeName(storedName)));
        const string otherType = "Other.Type, Aban360.UserPool.Application.Extra";
        Assert.Equal(otherType, UserPoolAssemblyNames.MapLegacyTypeName(otherType));
    }
}
