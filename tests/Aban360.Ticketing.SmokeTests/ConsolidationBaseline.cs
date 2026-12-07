using System.Reflection;
using System.Runtime.ExceptionServices;
using System.Text.Json;
using Aban360.UserPool.Application.Features.Ticketing.Services;
using Microsoft.Extensions.DependencyInjection;

// Old contracts exist only in tests. Run the same workflow assertions against the
// frozen handlers and the actual consolidated services without rewriting them.
internal static class ConsolidationBaseline
{
    public static readonly Operation[] Operations = JsonSerializer.Deserialize<Operation[]>(
        File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "TicketOperations.json")))!;

    public static void UseConsolidatedServices(IServiceCollection services)
    {
        var assembly = typeof(ConsolidationBaseline).Assembly;
        foreach (var group in Operations.GroupBy(o => o.OldContract))
        {
            var contract = assembly.GetType(group.Key, true)!;
            Type serviceType = typeof(ITicketService).Assembly.GetType(group.First().Service, true)!;
            var methods = group.ToDictionary(o => o.OldMethod, o => o.Method);
            services.AddScoped(contract, sp =>
            {
                var proxy = DispatchProxy.Create(contract, typeof(ConsolidatedHandlerProxy));
                ((ConsolidatedHandlerProxy)proxy).Target = sp.GetRequiredService(serviceType);
                ((ConsolidatedHandlerProxy)proxy).Methods = methods;
                return proxy;
            });
        }
    }

    public static void UseOriginalHandlers(IServiceCollection services)
    {
        Assembly assembly = typeof(ConsolidationBaseline).Assembly;
        foreach (Operation operation in Operations.DistinctBy(operation => operation.OldContract))
            services.AddScoped(assembly.GetType(operation.OldContract, true)!, assembly.GetType(operation.Original, true)!);
    }

    public record Operation(string Feature, string Original, string OldContract, string Service, string Method, string OldMethod);
}

public class ConsolidatedHandlerProxy : DispatchProxy
{
    public object Target { get; set; } = null!;
    public Dictionary<string, string> Methods { get; set; } = null!;
    protected override object? Invoke(MethodInfo? targetMethod, object?[]? args)
    {
        try { return Target.GetType().GetMethod(Methods[targetMethod!.Name])!.Invoke(Target, args); }
        catch (TargetInvocationException ex) when (ex.InnerException is not null)
        { ExceptionDispatchInfo.Capture(ex.InnerException).Throw(); throw; }
    }
}
