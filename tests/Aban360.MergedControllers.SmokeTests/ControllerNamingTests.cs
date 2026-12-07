using System.Reflection;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.ActionConstraints;
using Microsoft.AspNetCore.Mvc.ApplicationParts;
using Microsoft.AspNetCore.Mvc.Controllers;
using Microsoft.AspNetCore.Mvc.Infrastructure;
using Microsoft.Extensions.DependencyInjection;
using Xunit;
using ApiController = Aban360.Api.Controllers.V1.BaseController;
using BridgeController = Aban360.BrdigeApi.Controllers.V1.BaseController;
using SubscriptionController = Aban360.Api.Controllers.V1.ReportPool.ConsumersInfo.SubscriptionController;

public sealed class ControllerNamingTests
{
    [Theory]
    [InlineData(typeof(ApiController))]
    [InlineData(typeof(BridgeController))]
    public void ControllerDependenciesUseDescriptiveNames(Type baseController)
    {
        Type[] controllers = baseController.Assembly.GetTypes()
            .Where(type => !type.IsAbstract && typeof(ControllerBase).IsAssignableFrom(type))
            .ToArray();
        Assert.NotEmpty(controllers);

        foreach (Type controller in controllers)
        {
            foreach (FieldInfo field in controller.GetFields(BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.DeclaredOnly))
            {
                Assert.DoesNotMatch(@"^_?c\d+_", field.Name);
            }

            foreach (ConstructorInfo constructor in controller.GetConstructors())
            {
                foreach (ParameterInfo parameter in constructor.GetParameters())
                {
                    Assert.DoesNotMatch(@"^_?c\d+_", parameter.Name!);
                }
            }
        }
    }

    [Fact]
    public void SubscriptionActionsKeepTheirRoutesVerbsAndAccess()
    {
        ServiceCollection services = new();
        services.AddLogging();
        services.AddControllers().ConfigureApplicationPartManager(manager =>
        {
            manager.ApplicationParts.Clear();
            manager.ApplicationParts.Add(new AssemblyPart(typeof(SubscriptionController).Assembly));
        });
        using ServiceProvider provider = services.BuildServiceProvider();
        ControllerActionDescriptor[] actions = provider.GetRequiredService<IActionDescriptorCollectionProvider>()
            .ActionDescriptors.Items.OfType<ControllerActionDescriptor>()
            .Where(action => action.ControllerTypeInfo.AsType() == typeof(SubscriptionController))
            .ToArray();

        Assert.Equal(new[]
        {
            "GET v1/subscription/summary/{billId}",
            "POST v1/subscription/events-summary",
            "POST v1/subscription/events-summary-lastdb",
            "POST v1/subscription/reconcile-debt",
            "POST v1/subscription/sti",
            "POST v1/subscription/sti-lastdb",
            "POST v1/subscription/summary",
        }, actions.SelectMany(action => action.ActionConstraints!.OfType<HttpMethodActionConstraint>()
            .SelectMany(constraint => constraint.HttpMethods)
            .Select(method => $"{method} {action.AttributeRouteInfo!.Template}"))
            .OrderBy(route => route, StringComparer.Ordinal));

        Assert.NotNull(typeof(SubscriptionController).GetCustomAttribute<AuthorizeAttribute>(inherit: true));
        foreach (ControllerActionDescriptor action in actions)
        {
            string? route = action.AttributeRouteInfo?.Template;
            bool anonymous = action.MethodInfo.GetCustomAttributes(inherit: true).OfType<IAllowAnonymous>().Any();
            bool expectedAnonymous = route == "v1/subscription/sti";
            Assert.True(expectedAnonymous == anonymous, $"Unexpected anonymous access for {route} ({action.MethodInfo.Name}).");
            AuthorizeAttribute[] authorization = action.MethodInfo.GetCustomAttributes<AuthorizeAttribute>(inherit: true).ToArray();
            if (route == "v1/subscription/events-summary-lastdb")
                Assert.Equal("Admin", Assert.Single(authorization).Roles);
            else
                Assert.Empty(authorization);
        }
    }
}
