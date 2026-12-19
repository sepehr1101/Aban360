using System.Reflection;
using System.Text.Json;
using Aban360.Api.Controllers.V1;
using Aban360.Api.Controllers.V1.MeterPool.Reading;
using Aban360.Api.Filters;
using Aban360.CalculationPool.Domain.Features.MeterReading.Dtos.Commands;
using Aban360.CalculationPool.Domain.Features.MeterReading.Dtos.Queries;
using Aban360.Common.BaseEntities;
using Aban360.Common.Categories.ApiResponse;
using Aban360.UserPool.Application.Features.Auth.Services;
using Aban360.UserPool.Domain.Constants;
using Aban360.UserPool.Domain.Features.Auth.Dto.Queries;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Controllers;
using Microsoft.AspNetCore.Mvc.Infrastructure;
using Microsoft.AspNetCore.Mvc.ApplicationParts;
using Microsoft.AspNetCore.Mvc.ActionConstraints;
using Microsoft.AspNetCore.Authorization;
using Microsoft.Extensions.DependencyInjection;

public sealed class ExistingScenariosTests
{
    [Xunit.Fact]
    public void ExistingScenarios() => Main([]);

    [Xunit.Fact]
    public async Task MeterReadersUseTheReaderRoleAndTheRequestedZone()
    {
        const int zoneId = 131420;
        using CancellationTokenSource cancellation = new();
        UserQueryDto reader = new() { Username = "101", DisplayName = "Reader" };
        MeterReadersController controller = new(new ReaderSearch(zoneId, cancellation.Token, reader));

        IActionResult response = await controller.GetReadersByZone(zoneId, cancellation.Token);

        OkObjectResult result = Xunit.Assert.IsType<OkObjectResult>(response);
        ApiResponseEnvelope<IEnumerable<UserQueryDto>> envelope =
            Xunit.Assert.IsType<ApiResponseEnvelope<IEnumerable<UserQueryDto>>>(result.Value);
        Xunit.Assert.Same(reader, Xunit.Assert.Single(envelope.Data!));
    }

    private sealed class ReaderSearch(int expectedZoneId, CancellationToken expectedToken, UserQueryDto reader)
        : IUserSearchService
    {
        public Task<IEnumerable<UserQueryDto>> SearchByRoleAndZoneAsync(int roleId, int zoneId, CancellationToken cancellationToken)
        {
            Xunit.Assert.Equal(40, roleId);
            Xunit.Assert.Equal(expectedZoneId, zoneId);
            Xunit.Assert.Equal(expectedToken, cancellationToken);
            return Task.FromResult<IEnumerable<UserQueryDto>>([reader]);
        }

        public Task<IEnumerable<UserQueryDto>> SearchAsync(SearchUserDto input, CancellationToken cancellationToken) =>
            throw new NotSupportedException();

        public Task<IEnumerable<UserQueryDto>> SearchByRoleAsync(int roleId, CancellationToken cancellationToken) =>
            throw new NotSupportedException();
    }

    internal static void Main(string[] args)
    {
        var groups=JsonSerializer.Deserialize<Group[]>(File.ReadAllText(Path.Combine(AppContext.BaseDirectory,"Groups.json")))!;
        var api=typeof(BaseController).Assembly;
        var originals=Assembly.GetExecutingAssembly().GetTypes().Where(t=>t.Namespace?.Contains(".BeforeBatch151.")==true&&typeof(ControllerBase).IsAssignableFrom(t)).ToArray();
        var current=groups.Select(g=>api.GetType(g.Controller,true)!).ToArray();
        ControllerActionDescriptor[] Discover(Type[] types){var s=new ServiceCollection();s.AddLogging();s.AddControllers().ConfigureApplicationPartManager(m=>{m.ApplicationParts.Clear();foreach(var a in types.Select(t=>t.Assembly).Distinct())m.ApplicationParts.Add(new AssemblyPart(a));m.FeatureProviders.Add(new SelectTypes(types));});using var p=s.BuildServiceProvider();return p.GetRequiredService<IActionDescriptorCollectionProvider>().ActionDescriptors.Items.OfType<ControllerActionDescriptor>().ToArray();}
        var old=Discover(originals);var now=Discover(current);var all=Discover(api.GetTypes().Where(t=>!t.IsAbstract&&typeof(ControllerBase).IsAssignableFrom(t)).ToArray());int checks=0;
        void Check(bool b,string msg){if(!b)throw new Exception(msg);checks++;}
        string[] Verbs(ControllerActionDescriptor a)=>a.ActionConstraints?.OfType<HttpMethodActionConstraint>().SelectMany(c=>c.HttpMethods).Distinct().Order().ToArray()??[];
        var bodyBoundPostOnlyRoutes = new HashSet<string>(StringComparer.Ordinal)
        {
            "v1/meter-reading/generate-list",
            "v1/usage/excel/{connectionId}",
            "v1/usage/raw",
        };
        string[] ExpectedVerbs(ControllerActionDescriptor original) =>
            bodyBoundPostOnlyRoutes.Contains(original.AttributeRouteInfo?.Template ?? "")
                ? Verbs(original).Where(verb => verb != "GET").ToArray()
                : Verbs(original);
        string Key(ControllerActionDescriptor a)=>a.AttributeRouteInfo?.Template+"|"+string.Join(",",Verbs(a));
        Check(groups.Length==11,"Expected nine consolidated classes and two preserved Estate classes");ControllerActionDescriptor reconcile = Xunit.Assert.Single(now, action => Key(action) == "v1/subscription/reconcile-debt|POST");
        Xunit.Assert.Equal("ReconcileDebt", reconcile.ActionName);
        Xunit.Assert.NotNull(reconcile.MethodInfo.GetParameters()[0].GetCustomAttribute<FromBodyAttribute>());
        ControllerActionDescriptor androidBackup = Xunit.Assert.Single(now, action => Key(action) == "v1/meter-reading/android-backup|POST");
        Xunit.Assert.Equal("UploadAndroidBackup", androidBackup.ActionName);
        Xunit.Assert.Equal("multipart/form-data", Xunit.Assert.Single(androidBackup.MethodInfo.GetCustomAttribute<ConsumesAttribute>()!.ContentTypes));
        Xunit.Assert.Single(all, action => action.AttributeRouteInfo?.Template == "v1/meter-reading/android-backup");
        ControllerActionDescriptor meterReaders = Xunit.Assert.Single(all,
            action => action.AttributeRouteInfo?.Template == "v1/meter-reading/readers/{zoneId:int:min(1)}");
        Xunit.Assert.Equal(nameof(MeterReadersController.GetReadersByZone), meterReaders.ActionName);
        Xunit.Assert.Equal(new[] { "GET" }, Verbs(meterReaders));
        Xunit.Assert.Equal(new[] { "zoneId", "cancellationToken" }, meterReaders.Parameters.Select(parameter => parameter.Name));
        // GenerateBill was intentionally added after the original Batch151 consolidation.
        ControllerActionDescriptor generateBill = Xunit.Assert.Single(now,
            action => action.AttributeRouteInfo?.Template == "v1/meter-reading/generate-bill/{boundId}");
        Xunit.Assert.Equal(typeof(MeterReadingController), generateBill.ControllerTypeInfo.AsType());
        Xunit.Assert.Equal(nameof(MeterReadingController.GenerateBill), generateBill.ActionName);
        Xunit.Assert.Equal(new[] { "GET" }, Verbs(generateBill));
        Xunit.Assert.Equal(new[] { "boundId", "cancellationToken" }, generateBill.Parameters.Select(parameter => parameter.Name));
        Xunit.Assert.Equal(new[] { typeof(Guid), typeof(CancellationToken) }, generateBill.Parameters.Select(parameter => parameter.ParameterType));
        Xunit.Assert.Equal(typeof(Task<IActionResult>), generateBill.MethodInfo.ReturnType);
        ProducesResponseTypeAttribute generateBillResponse = Xunit.Assert.Single(generateBill.MethodInfo.GetCustomAttributes<ProducesResponseTypeAttribute>());
        Xunit.Assert.Equal(200, generateBillResponse.StatusCode);
        Xunit.Assert.Equal(typeof(ApiResponseEnvelope<ReportOutput<MeterReadingDetailHeaderOutputDto, MeterReadingDetailCreateDto>>), generateBillResponse.Type);
        Xunit.Assert.Single(all, action => action.AttributeRouteInfo?.Template == generateBill.AttributeRouteInfo?.Template);
        now = now.Where(action => action != reconcile && action != androidBackup && action != generateBill).ToArray();
        Check(old.Length == now.Length,
            $"Action count changed from {old.Length} to {now.Length}. " +
            $"Removed: {string.Join(", ", old.Select(Key).Except(now.Select(Key)))}. " +
            $"Added: {string.Join(", ", now.Select(Key).Except(old.Select(Key)))}.");
        foreach(var a in old){var group=groups.Single(g=>g.Originals.Contains(a.ControllerTypeInfo.FullName!.Replace(".BeforeBatch151.",".")));var b=now.Single(n=>n.ControllerTypeInfo.FullName==group.Controller&&n.AttributeRouteInfo?.Template==a.AttributeRouteInfo?.Template&&Verbs(n).SequenceEqual(ExpectedVerbs(a)));Check(a.ActionName==b.ActionName,"Action name "+Key(a));
         string Param(ParameterInfo p)=>p.ParameterType.FullName+" "+p.Name+" "+p.IsOptional+" "+p.DefaultValue+" "+string.Join("|",p.GetCustomAttributes().Where(x=>x.GetType().Namespace!="System.Runtime.CompilerServices").Select(x=>x.GetType().FullName).Order());
         Check(a.MethodInfo.GetParameters().Select(Param).SequenceEqual(b.MethodInfo.GetParameters().Select(Param)),"Parameters "+Key(a));Check(a.MethodInfo.ReturnType==b.MethodInfo.ReturnType,"Return type "+Key(a));
         bool removedAnonymousAccess = Key(b) == "v1/subscription/sti-lastdb|POST";
         if (Key(b) == "v1/subscription/events-summary-lastdb|POST")
         {
             // The admin-only restriction was deliberately removed; inherited authentication remains mandatory.
             Xunit.Assert.Empty(b.MethodInfo.GetCustomAttributes<AuthorizeAttribute>());
             Xunit.Assert.False(b.MethodInfo.IsDefined(typeof(AllowAnonymousAttribute), true));
             Xunit.Assert.True(b.ControllerTypeInfo.IsDefined(typeof(AuthorizeAttribute), true));
         }
         string[] Metadata(MethodInfo m, Type? expectedDifference) => m.GetCustomAttributesData()
             .Where(c => c.AttributeType.Namespace != "System.Runtime.CompilerServices"
                 && c.AttributeType != typeof(ActionNameAttribute) && c.AttributeType != typeof(RouteAttribute)
                 && !typeof(Microsoft.AspNetCore.Mvc.Routing.HttpMethodAttribute).IsAssignableFrom(c.AttributeType)
                 && c.AttributeType != typeof(EndpointAuthorizationAttribute)
                 && c.AttributeType != expectedDifference
                 && !(c.AttributeType == typeof(TypeFilterAttribute) && c.ConstructorArguments.FirstOrDefault().Value is Type ft && ft == typeof(EndpointAuthorizationFilter)))
             .Select(c => c.AttributeType.FullName + ":" + string.Join("|", c.ConstructorArguments) + ":" + string.Join("|", c.NamedArguments.OrderBy(n => n.MemberName)))
             .Order().ToArray();
         Check(Metadata(a.MethodInfo, removedAnonymousAccess ? typeof(AllowAnonymousAttribute) : null)
             .SequenceEqual(Metadata(b.MethodInfo, null)),
             "Action filters, authorization policy or request limits changed " + Key(a));
         string[] Responses(MethodInfo m)=>m.GetCustomAttributes<ProducesResponseTypeAttribute>().Select(r=>r.Type.FullName+":"+r.StatusCode).Order().ToArray();Check(Responses(a.MethodInfo).SequenceEqual(Responses(b.MethodInfo)),"Response "+Key(a));
         bool Attr<T>(ControllerActionDescriptor d)where T:Attribute=>d.MethodInfo.IsDefined(typeof(T),true)||d.ControllerTypeInfo.IsDefined(typeof(T),true);
         Check(Attr<AuthorizeAttribute>(a) == Attr<AuthorizeAttribute>(b)
             && (!removedAnonymousAccess && Attr<AllowAnonymousAttribute>(a)) == Attr<AllowAnonymousAttribute>(b), "Authorization " + Key(a));
         var auth=a.MethodInfo.GetCustomAttributes<TypeFilterAttribute>().SingleOrDefault(f=>f.ImplementationType==typeof(EndpointAuthorizationFilter));Check(auth==null?b.MethodInfo.GetCustomAttribute<EndpointAuthorizationAttribute>()==null:b.MethodInfo.GetCustomAttribute<EndpointAuthorizationAttribute>()?.ControllerName==a.ControllerName,"Permission key "+Key(a));
         Check(a.MethodInfo.GetCustomAttribute<ConsumesAttribute>()?.ContentTypes.SequenceEqual(b.MethodInfo.GetCustomAttribute<ConsumesAttribute>()?.ContentTypes??[])??b.MethodInfo.GetCustomAttribute<ConsumesAttribute>()==null,"Consumes "+Key(a));
         foreach(var verb in ExpectedVerbs(a))Check(all.Count(n=>string.Equals(n.AttributeRouteInfo?.Template,a.AttributeRouteInfo?.Template,StringComparison.OrdinalIgnoreCase)&&Verbs(n).Contains(verb))==1,"Ambiguous route "+Key(a));
        }
        foreach(var t in current){var c=t.GetConstructors().Single();var obj=c.Invoke(c.GetParameters().Select(p=>DispatchProxy.Create(p.ParameterType,typeof(NoCalls))).ToArray());Check(obj!=null,"Construction "+t.Name);}
        var exportName="batch151-regression.csv";var exportPath=Path.Combine(AppContext.BaseDirectory,"AppData","Excels",exportName);
        try{Aban360.Api.Tools.ControllerInspector.ExportControllerActions(exportName);var rows=File.ReadAllLines(exportPath);foreach(var a in now.Where(a=>typeof(BaseController).IsAssignableFrom(a.ControllerTypeInfo.AsType()))){var c=a.MethodInfo.GetCustomAttribute<EndpointAuthorizationAttribute>()?.ControllerName??a.ControllerName;Check(rows.Any(r=>r.EndsWith($", {c}, {a.ActionName}, {a.AttributeRouteInfo?.Template}",StringComparison.Ordinal)),"Exported identity or route "+Key(a));}}finally{if(File.Exists(exportPath))File.Delete(exportPath);}
        Console.WriteLine($"PASS: {checks} checks; {groups.Length} controllers; {old.Length} actions; {old.Sum(a=>ExpectedVerbs(a).Length)} HTTP/route combinations; no database access.");
    }
}

public record Group(string Controller,string[] Originals);
public class NoCalls:DispatchProxy{protected override object? Invoke(MethodInfo? m,object?[]? args)=>throw new Exception("Unexpected dependency call "+m?.Name);}
class SelectTypes(Type[] types):IApplicationFeatureProvider<ControllerFeature>{public void PopulateFeature(IEnumerable<ApplicationPart> parts,ControllerFeature f){for(int i=f.Controllers.Count-1;i>=0;i--)if(!types.Contains(f.Controllers[i].AsType()))f.Controllers.RemoveAt(i);}}
