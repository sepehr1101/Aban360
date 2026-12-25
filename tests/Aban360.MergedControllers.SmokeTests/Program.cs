using System.Reflection;
using System.Security.Claims;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Net;
using System.Net.Http.Headers;
using Aban360.Api.Filters;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.ActionConstraints;
using Microsoft.AspNetCore.Mvc.ApplicationParts;
using Microsoft.AspNetCore.Mvc.Controllers;
using Microsoft.AspNetCore.Mvc.Infrastructure;
using Microsoft.AspNetCore.Routing.Patterns;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

[assembly: Xunit.CollectionBehavior(DisableTestParallelization = true)]

public sealed class ExistingScenariosTests
{
    [Xunit.Fact]
    public Task ExistingScenarios() => Main([]);

    [Xunit.Theory]
    [Xunit.InlineData("--sales-reports")]
    [Xunit.InlineData("--compact")]
    [Xunit.InlineData("--next28")]
    [Xunit.InlineData("--operations19")]
    [Xunit.InlineData("--workflow10")]
    [Xunit.InlineData("--management20")]
    [Xunit.InlineData("--auxiliary10")]
    [Xunit.InlineData("--critical10")]
    public Task AdditionalScenarios(string option) => Main([option]);

    internal static async Task Main(string[] args)
    {

        if (args.Contains("--sales-reports"))
        {
            await SalesReportsChecks.Run();
            return;
        }
        if (args.Contains("--compact"))
        {
            await CompactRuntimeChecks.Run();
            return;
        }
        if (args.Contains("--next28"))
        {
            await Next28Checks.RunFocused();
            return;
        }
        if (args.Contains("--operations19"))
        {
            await Operations19Checks.RunFocused();
            return;
        }
        if (args.Contains("--workflow10"))
        {
            await Workflow10Checks.RunFocused();
            return;
        }
        if (args.Contains("--management20"))
        {
            await Management20Checks.RunFocused();
            return;
        }
        if (args.Contains("--auxiliary10"))
        {
            await Auxiliary10Checks.RunFocused();
            return;
        }
        if (args.Contains("--critical10"))
        {
            await Critical10Checks.RunFocused();
            return;
        }
        var root = FindRoot();
        var fixturePath = Path.Combine(root, "tests", "Aban360.MergedControllers.SmokeTests", "Contracts.json");
        var assemblies = new Dictionary<string, Assembly>
        {
            ["Api"] = typeof(Aban360.Api.Controllers.V1.BaseController).Assembly,
            ["Bridge"] = typeof(Aban360.BrdigeApi.Controllers.V1.BaseController).Assembly
        };
        var descriptors = assemblies.ToDictionary(p => p.Key, p => Discover(p.Value));
        if (args.Contains("--capture"))
        {
            // Explicit maintenance command only. Ordinary execution never updates the baseline.
            var names = new HashSet<string>();
            using (var baseline = JsonDocument.Parse(File.ReadAllText(Path.Combine(root, "tests/Aban360.ControllerConsolidation.SmokeTests/PreMergeEndpoints.json"))))
                foreach (var item in baseline.RootElement.EnumerateArray()) names.Add(item.GetProperty("Controller").GetString()!);
            foreach (var file in Directory.GetFiles(Path.Combine(root, "tests"), "Groups.json", SearchOption.AllDirectories)
                .Where(p => !p.Contains(Path.DirectorySeparatorChar + "bin" + Path.DirectorySeparatorChar) && !p.Contains(Path.DirectorySeparatorChar + "obj" + Path.DirectorySeparatorChar)))
            {
                using var document = JsonDocument.Parse(File.ReadAllText(file));
                foreach (var group in document.RootElement.EnumerateArray()) names.Add(group.GetProperty("Controller").GetString()!);
            }
            // The first additional batch predates Groups.json; its explicit test selection is authoritative too.
            var legacySelection = File.ReadAllText(Path.Combine(root, "tests/Aban360.ControllerBatch110.RegressionTests/Program.cs"));
            var declaration = System.Text.RegularExpressions.Regex.Match(legacySelection, @"var names = new HashSet<string>\s*\{([^}]+)\}").Groups[1].Value;
            if (declaration.Length == 0) throw new Exception("Unable to read the pinned batch-110 coverage selection.");
            var legacyNames = System.Text.RegularExpressions.Regex.Matches(declaration, "\"([^\"]+)\"").Select(m => m.Groups[1].Value).ToHashSet();
            foreach (var type in assemblies["Api"].GetTypes().Where(t => legacyNames.Contains(t.Name))) names.Add(type.FullName!);
            var captured = descriptors.SelectMany(p => p.Value.Where(a => names.Contains(a.ControllerTypeInfo.FullName!)).Select(a => Describe(p.Key, a)))
                .OrderBy(c => c.Project).ThenBy(c => c.Route).ThenBy(c => string.Join(",", c.Verbs)).ToArray();
            File.WriteAllText(fixturePath, JsonSerializer.Serialize(captured, new JsonSerializerOptions { WriteIndented = true }) + Environment.NewLine);
            Console.WriteLine($"Captured {captured.Length} contracts. Review this file before committing it.");
            return;
        }
        var expected = JsonSerializer.Deserialize<Contract[]>(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Contracts.json")))!;
        Contract collectBillsReport = expected.Single(contract =>
            contract.Project == "Api" && contract.Route == "v1/collect-bills/get");
        Contract reviewedCollectBillsReport = collectBillsReport with
        {
            Shapes = collectBillsReport.Shapes.Select(shape => shape
                .Replace("firstStepInsertDateTime:DateTime:NotNull:;groupingId", "firstStepInsertDateTime:DateTime:NotNull:;firstStepTitle:String:NotNull:;groupingId")
                .Replace("lastStepInserteDateTimeJalali:String:NotNull:}", "lastStepInserteDateTimeJalali:String:NotNull:;lastStepTitle:String:NotNull:}")).ToArray(),
        };
        expected = expected.Select(contract => contract == collectBillsReport
            ? reviewedCollectBillsReport with { Verbs = ["POST"] }
            : contract).Append(reviewedCollectBillsReport with
            {
                Verbs = ["GET"],
                Action = "GetFileByQuery",
                Parameters = collectBillsReport.Parameters.Select(parameter => parameter.EndsWith(":Body", StringComparison.Ordinal)
                    ? parameter[..^5] + ":Query"
                    : parameter).ToArray(),
                Filters = collectBillsReport.Filters.Where(filter => filter != "DebuggerStepThroughAttribute::").ToArray(),
            }).ToArray();
        expected = expected.Select(contract => contract.Project == "Api" &&
            contract.Route is "v1/collect-bills/send-file" or "v1/collect-bills/send-file/{day}"
            ? contract with
            {
                Verbs = ["POST"],
                Responses = ["200:Void"],
                Shapes = contract.Shapes.Where(shape => !shape.StartsWith("output:", StringComparison.Ordinal)).Append("output:200:Void").ToArray(),
                Filters = contract.Filters.Select(filter => filter.StartsWith("ProducesResponseTypeAttribute:", StringComparison.Ordinal)
                    ? "ProducesResponseTypeAttribute:200:"
                    : filter).Concat(contract.Route.EndsWith("/{day}", StringComparison.Ordinal)
                        ? ["ObsoleteAttribute:در توسعه جدید استفاده نشود؛ برای ارسال دیروز از send-file و برای دانلود تاریخ مشخص از file-create استفاده کنید.:"]
                        : Array.Empty<string>()).OrderBy(filter => filter, StringComparer.Ordinal).ToArray(),
            }
            : contract).ToArray();
        expected = expected.Append(new Contract("Api", "v1/collect-bills/send-file/by-date", ["POST"], "SendFileByDate",
            ["CollectBillsDateRangeInputDto input:False:required:NotNull:Body", "ILogger<CollectBillsController> logger:False:required:NotNull:Services", "CancellationToken cancellationToken:False:required:NotNull:Special"],
            "Task<IActionResult>", [], ["||"], false, true, null,
            ["DebuggerStepThroughAttribute::"], [],
            ["input:input:CollectBillsDateRangeInputDto{fromDateJalali:String:NotNull:;toDateJalali:String:NotNull:}", "input:logger:ILogger<CollectBillsController>"])).ToArray();
        expected = expected.Select(ProjectReviewedDtoChanges).ToArray();
        Contract trackingFlow = expected.Single(contract => contract.Project == "Api" && contract.Route == "v1/tracking/display-flow");
        expected = expected.Append(trackingFlow with
        {
            Verbs = ["GET"],
            Parameters = trackingFlow.Parameters.Select(parameter => parameter.EndsWith(":Body", StringComparison.Ordinal)
                ? parameter[..^5] + ":Query"
                : parameter).ToArray(),
        }).ToArray();
        expected = expected.Select(contract => (contract.Project, contract.Route) switch
        {
            ("Api", "v1/subscription/sti-lastdb") => contract with
            {
                Anonymous = false,
                RequiresAuthorization = true,
                Filters = contract.Filters.Where(filter => filter != "AllowAnonymousAttribute::").ToArray(),
            },
            _ => contract,
        }).ToArray();
        Contract subscriptionSummary = expected.Single(contract => contract.Route == "v1/subscription/summary");
        Contract debtResponse = expected.Single(contract => contract.Route == "v1/meter-reading/finish");
        expected = expected.Append(subscriptionSummary with
        {
            Route = "v1/subscription/reconcile-debt",
            Action = "ReconcileDebt",
            Verbs = ["POST"],
            Parameters = ["SearchInput input:False:required:NotNull:Body", "CancellationToken cancellationToken:False:required:NotNull:Special"],
            Responses = debtResponse.Responses,
            Filters = debtResponse.Filters,
            Shapes = [subscriptionSummary.Shapes.Single(shape => shape.StartsWith("input:", StringComparison.Ordinal))
                .Replace("input:searchInput:", "input:input:", StringComparison.Ordinal),
                debtResponse.Shapes.Single(shape => shape.StartsWith("output:", StringComparison.Ordinal))]
        }).ToArray();
        int checks = 0, httpCases = 0;
        static Contract ProjectReviewedDtoChanges(Contract contract)
        {
            if ((contract.Project, contract.Route) is ("Api", "v1/subscription/events-summary" or "v1/subscription/events-summary-lastdb") or ("Bridge", "v1/water/events-summary"))
                return contract with
                {
                    Shapes = contract.Shapes.Select(shape => shape
                        .Replace(";readingNumber:String:NotNull:;remained:Int64:NotNull:;reportDateJalali:", ";readingNumber:String:NotNull:;regionId:Int32:NotNull:;regionTitle:String:NotNull:;remained:Int64:NotNull:;reportDateJalali:", StringComparison.Ordinal)
                        .Replace(";waterReplacementNumber:String:NotNull:;zoneId:Int32:NotNull:}", ";waterReplacementNumber:String:NotNull:;zoneId:Int32:NotNull:;zoneTitle:String:NotNull:}", StringComparison.Ordinal)).ToArray()
                };
            if (contract.Project != "Api") return contract;
            const string sortShape = "sort:List<T><TicketSortCriterion{direction:String:Nullable:;field:String:Nullable:}>:Nullable:;";
            return contract.Route switch
            {
                "v1/assessment/set-light-result" or "v1/assessment/set-pre-result" => contract with
                {
                    Shapes = contract.Shapes.Select(shape => shape.Replace(";counterType:Boolean:NotNull:", ";counterType:Int32:NotNull:", StringComparison.Ordinal).Replace(";siphon100:",
                        ";sewageCommercialUnit:Int32:NotNull:;sewageContractualCapacity:Int32:NotNull:;sewageDomesticUnit:Int32:NotNull:;sewageOtherUnit:Int32:NotNull:;siphon100:",
                        StringComparison.Ordinal)).ToArray()
                },
                // Assessment result accepts independent, optional sewage measurements.
                "v1/assessment/result" or "v1/assessment/result-completion" => contract with
                {
                    Shapes = contract.Shapes.Select(shape => shape.Replace(";siphon100:",
                        ";sewageCommercialUnit:Int32?:Nullable:;sewageContractualCapacity:Int32?:Nullable:;sewageDomesticUnit:Int32?:Nullable:;sewageOtherUnit:Int32?:Nullable:;siphon100:",
                        StringComparison.Ordinal)).ToArray()
                },
                "v1/bill-return-cause/all" or "v1/bill-return-cause/get/{id}" or "v1/bill-return-cause/create" or "v1/bill-return-cause/update" => contract with
                {
                    Shapes = contract.Shapes.Select(shape => shape
                        .Replace("BillReturnCauseGetDto{code:Int32:NotNull:;", "BillReturnCauseGetDto{code:Int32:NotNull:;hasConsumption:Boolean:NotNull:;", StringComparison.Ordinal)
                        .Replace("BillReturnCauseCreateDto{code:Int32:NotNull:;", "BillReturnCauseCreateDto{code:Int32:NotNull:;hasConsumption:Boolean:NotNull:;", StringComparison.Ordinal)
                        .Replace("BillReturnCauseUpdateDto{code:Int32:NotNull:;", "BillReturnCauseUpdateDto{code:Int32:NotNull:;hasConsumption:Boolean?:Nullable:;", StringComparison.Ordinal)).ToArray()
                },
                "v1/customer-info/update/level2" => contract with
                {
                    Shapes = contract.Shapes.Select(shape => shape
                        .Replace("meterInstallationDateJalali:String:NotNull:", "meterInstallationDateJalali:String:Nullable:", StringComparison.Ordinal)
                        .Replace("siphonInstallationDateJalali:String:NotNull:", "siphonInstallationDateJalali:String:Nullable:", StringComparison.Ordinal)
                        .Replace("waterInstalltionRegistareDate:String:NotNull:", "waterInstalltionRegistareDate:String:Nullable:", StringComparison.Ordinal)
                        .Replace("sewageInstalltionRegistareDate:String:NotNull:", "sewageInstalltionRegistareDate:String:Nullable:", StringComparison.Ordinal)).ToArray()
                },
                "v1/ticket-message/list" => contract with { Shapes = contract.Shapes.Select(shape =>
                    shape.StartsWith("input:", StringComparison.Ordinal)
                        ? shape.Replace(";ticketId:", ";" + sortShape + "ticketId:", StringComparison.Ordinal)
                        : shape).ToArray() },
                "v1/ticket/list" or "v1/ticket/my-list" or "v1/ticket/my-report" or "v1/ticket/report" =>
                    contract with { Shapes = contract.Shapes.Select(shape =>
                        shape.StartsWith("input:", StringComparison.Ordinal)
                            ? shape.Replace(";statusId:", ";" + sortShape + "statusId:", StringComparison.Ordinal)
                            : shape).ToArray() },
                "v1/reading-block/all/{readingBoundId}" or "v1/reading-block/single/{id}" => contract with
                {
                    Shapes = contract.Shapes.Select(shape => shape.Replace(
                        "ReadingBlockGetDto{fromReadingNumber:", "ReadingBlockGetDto{customerCount:Int32:NotNull:;fromReadingNumber:",
                        StringComparison.Ordinal)).ToArray()
                },
                "v1/reading-bound/all" or "v1/reading-bound/get-by-zone/{zoneId}" or "v1/reading-bound/single/{id}" => contract with
                {
                    Shapes = contract.Shapes.Select(shape => shape
                        .Replace("ReadingBoundGetDto{fromReadingNumber:", "ReadingBoundGetDto{customerCount:Int32:NotNull:;fromReadingNumber:", StringComparison.Ordinal)
                        .Replace("id:Int32:NotNull:;title:String:", "id:Int32:NotNull:;isGenerated:Boolean:NotNull:;isValid:Boolean:NotNull:;title:String:", StringComparison.Ordinal)).ToArray()
                },
                "v1/meter-reading/load" => contract with { Shapes = contract.Shapes.Select(ProjectReadingDetail).ToArray() },
                "v1/meter-reading/offload" => contract with { Shapes = contract.Shapes.Select(shape =>
                    shape.Replace("trackNumber:Int64:NotNull:;x:", "trackNumber:Int64:NotNull:;traverse:String:Nullable:;x:", StringComparison.Ordinal)).ToArray() },
                "v1/tracking/amount-confirmed/{trackId}" or "v1/tracking/assessment-seen/{trackId}" or
                "v1/tracking/calculatation-confirmed/{trackId}" or "v1/tracking/specified-customerNumber/{trackId}" =>
                    contract with { Shapes = contract.Shapes.Select(shape => shape.Replace(
                        "improvementOverall:Int32:NotNull:;meterDiamterId:", "improvementOverall:Int32:NotNull:;mainSiphon:Int32:NotNull:;meterDiamterId:", StringComparison.Ordinal)).ToArray() },
                _ => contract
            };
        }
        static string ProjectReadingDetail(string shape)
        {
            // Reading DTO cleanup removed unused fields and exposed Traverse and EmptyUnit.
            // ReadingLoad also added the calculated per-customer alarm flags.
            const string marker = "DetailDataOutputDto{";
            int start = shape.IndexOf(marker, StringComparison.Ordinal);
            if (start < 0) return shape;
            start += marker.Length;
            int end = shape.IndexOf('}', start);
            string[] removed = ["possibleAddress", "possibleBodySerial", "possibleReadingNumber", "possibleMobileNumber",
                "possiblePhoneNumber", "possibleDomesticUnit", "possibleCommercialUnit", "possibleOtherUnit",
                "possibleUsageId", "possibleEmptyUnit", "excludedForBazdid", "excludedForEslah", "jsonItems",
                "d1", "d2", "counterStatePosition", "preGuildId"];
            IEnumerable<string> fields = shape[start..end].Split(';')
                .Where(field => !removed.Contains(field[..field.IndexOf(':')]))
                .Select(field => field.Replace("sureName:", "surName:", StringComparison.Ordinal))
                .Concat(["emptyUnit:Int32:NotNull:", "traverse:String:Nullable:",
                    "alarms:ReaderAlarmsGetDto{isCloseCounterState:Boolean:NotNull:;isConstructionBranchType:Boolean:NotNull:;isMalfunctionCounterState:Boolean:NotNull:;isNoramalDeletionState:Boolean:NotNull:}:NotNull:"])
                .Order();
            return shape[..start] + string.Join(";", fields) + shape[end..];
        }
        void Check(bool ok, string message) { if (!ok) throw new InvalidOperationException(message); checks++; }
        Check(expected.Length > 0, "The contract fixture must not be empty.");
        Check(expected.Select(Key).Distinct().Count() == expected.Length, "Duplicate fixture keys.");
        var selected = new Dictionary<string, List<ControllerActionDescriptor>>();
        List<string> contractDifferences = [];
        foreach (var e in expected)
        {
            var matches = descriptors[e.Project].Where(a => a.AttributeRouteInfo?.Template == e.Route && Verbs(a).SequenceEqual(e.Verbs)).ToArray();
            if (matches.Length != 1)
            {
                contractDifferences.Add($"Missing or ambiguous endpoint: {Key(e)}");
                continue;
            }
            var current = matches.Single();
            Contract actual = Describe(e.Project, current);
            string[] changedFields = typeof(Contract).GetProperties()
                .Where(property => JsonSerializer.Serialize(property.GetValue(actual)) != JsonSerializer.Serialize(property.GetValue(e)))
                .Select(property => property.Name).ToArray();
            if (changedFields.Length != 0)
                contractDifferences.Add($"HTTP contract changed: {Key(e)} ({string.Join(", ", changedFields)})");
            foreach (var verb in e.Verbs)
                Check(descriptors[e.Project].Count(a => string.Equals(a.AttributeRouteInfo?.Template, e.Route, StringComparison.OrdinalIgnoreCase) && Verbs(a).Contains(verb)) == 1,
                    $"Overlapping HTTP route: {verb} {e.Route}");
            if (!selected.TryGetValue(e.Project, out var actions)) selected[e.Project] = actions = new();
            actions.Add(current);
        }
        Check(contractDifferences.Count == 0, string.Join(Environment.NewLine, contractDifferences));
        foreach (var project in selected)
        {
            var types = project.Value.Select(a => a.ControllerTypeInfo.AsType()).Distinct().ToArray();
            // Fail if an extra public action is accidentally exposed on one of these controllers.
            ControllerActionDescriptor[] unexpected = descriptors[project.Key]
                .Where(action => types.Contains(action.ControllerTypeInfo.AsType()) && !project.Value.Contains(action)).ToArray();
            Check(unexpected.Length == 0, "Unreviewed actions: " + string.Join(", ",
                unexpected.Select(action => $"{string.Join("/", Verbs(action))} {action.AttributeRouteInfo?.Template}")));
            foreach (var type in types)
            {
                var ctor = type.GetConstructors().Single();
                var dependencies = ctor.GetParameters().Select(p => DispatchProxy.Create(p.ParameterType, typeof(NoCalls))).ToArray();
                Check(ctor.Invoke(dependencies) is ControllerBase, "Constructor failed: " + type.Name);
            }
            await using var app = BuildHost(types);
            await app.StartAsync();
            using var client = app.GetTestClient();
            foreach (var contract in expected.Where(c => c.Project == project.Key))
            foreach (var verb in contract.Verbs)
            {
                bool requiresAdmin = contract.RequiresAuthorization && contract.Authorization.Contains("|Admin|");
                string?[] actors = requiresAdmin ? [null, "user", "admin"] : [null, "user"];
                foreach (string? actor in actors)
                {
                    using HttpRequestMessage request = new(new HttpMethod(verb), "/" + Materialize(contract.Route));
                    request.Content = new ByteArrayContent(Array.Empty<byte>());
                    request.Content.Headers.ContentType = new MediaTypeHeaderValue(contract.ContentTypes.FirstOrDefault() ?? "application/json");
                    if (actor is not null) request.Headers.Add("X-Regression-User", actor);
                    using HttpResponseMessage response = await client.SendAsync(request);
                    HttpStatusCode status = actor switch
                    {
                        null when contract.RequiresAuthorization => HttpStatusCode.Unauthorized,
                        "user" when requiresAdmin => HttpStatusCode.Forbidden,
                        _ => HttpStatusCode.NoContent,
                    };
                    Check(response.StatusCode == status,
                        $"HTTP routing/authentication changed: {Key(contract)} {verb}, actor={actor ?? "anonymous"}, got {(int)response.StatusCode}");
                    if (status == HttpStatusCode.NoContent) Check(response.Headers.Contains("X-Regression-Boundary"), "A request escaped the safety boundary.");
                    httpCases++;
                }
            }
        }
        checks += await WorkflowChecks.Run(descriptors["Api"]);
        checks += await PermissionChecks.Run(expected, descriptors["Api"]);
        checks += await CrudChecks.Run(expected, descriptors["Api"]);
        checks += await LookupServiceChecks.Run();
        checks += await ServiceConsolidationChecks.Run();
        Console.WriteLine($"PASS: {checks} checks; {expected.Length} frozen contracts; {selected.Sum(p => p.Value.Select(a => a.ControllerTypeInfo.FullName).Distinct().Count())} controllers; {httpCases} HTTP routing/authentication cases.");
        Console.WriteLine("No database, SMS provider, external HTTP service or real background job was invoked.");

        static string FindRoot() { var d = new DirectoryInfo(AppContext.BaseDirectory); while (d != null && !Directory.Exists(Path.Combine(d.FullName, "Aban360.Api"))) d = d.Parent; return d?.FullName ?? throw new Exception("Repository root missing."); }
        static string Key(Contract c) => c.Project + ":" + string.Join(",", c.Verbs) + ":" + c.Route;
        static string[] Verbs(ControllerActionDescriptor a) => a.ActionConstraints?.OfType<HttpMethodActionConstraint>().SelectMany(c => c.HttpMethods).Distinct().Order().ToArray() ?? [];
        static Contract Describe(string project, ControllerActionDescriptor a)
        {
            var nullable = new NullabilityInfoContext();
            var parameters = a.MethodInfo.GetParameters().Select(p => WireType(p.ParameterType) + " " + p.Name + ":" + p.IsOptional + ":" + (p.IsOptional ? p.DefaultValue?.ToString() ?? "null" : "required")
                + ":" + nullable.Create(p).ReadState + ":" + a.Parameters.Single(x => x.Name == p.Name).BindingInfo?.BindingSource?.Id).ToArray();
            var authorization = a.EndpointMetadata.OfType<IAuthorizeData>().Select(x => $"{x.Policy}|{x.Roles}|{x.AuthenticationSchemes}").Order().ToArray();
            bool anonymous = a.EndpointMetadata.OfType<IAllowAnonymous>().Any();
            var permission = a.MethodInfo.GetCustomAttribute<EndpointAuthorizationAttribute>();
            bool permissionFilter = a.FilterDescriptors.Any(f => f.Filter is TypeFilterAttribute t && t.ImplementationType == typeof(EndpointAuthorizationFilter));
            var responses = a.MethodInfo.GetCustomAttributes<ProducesResponseTypeAttribute>().Select(r => r.StatusCode + ":" + WireType(r.Type)).Order().ToArray();
            var filters = a.MethodInfo.GetCustomAttributesData().Where(x => x.AttributeType.Namespace != "System.Runtime.CompilerServices" && x.AttributeType != typeof(ActionNameAttribute)
                && x.AttributeType != typeof(RouteAttribute) && !typeof(Microsoft.AspNetCore.Mvc.Routing.HttpMethodAttribute).IsAssignableFrom(x.AttributeType)
                && x.AttributeType != typeof(EndpointAuthorizationAttribute) && !(x.AttributeType == typeof(TypeFilterAttribute) && x.ConstructorArguments.FirstOrDefault().Value is Type t && t == typeof(EndpointAuthorizationFilter)))
                .Select(x => x.AttributeType.Name + ":" + string.Join("|", x.ConstructorArguments.Select(AttributeValue)) + ":" + string.Join("|", x.NamedArguments.OrderBy(n => n.MemberName).Select(n => n.MemberName + "=" + AttributeValue(n.TypedValue)))).Order().ToArray();
            var shapes = a.MethodInfo.GetParameters().Where(p => p.ParameterType != typeof(CancellationToken)).Select(p => "input:" + p.Name + ":" + Shape(p.ParameterType))
                .Concat(a.MethodInfo.GetCustomAttributes<ProducesResponseTypeAttribute>().Select(r => "output:" + r.StatusCode + ":" + Shape(r.Type))).Order().ToArray();
            var consumes = a.EndpointMetadata.OfType<ConsumesAttribute>().SelectMany(x => x.ContentTypes).Distinct().Order().ToArray();
            return new(project, a.AttributeRouteInfo!.Template!, Verbs(a), a.ActionName, parameters, WireType(a.MethodInfo.ReturnType), responses, authorization, anonymous,
                authorization.Length > 0 && !anonymous, permissionFilter ? (permission?.ControllerName ?? a.ControllerName) + "." + a.ActionName : null, filters, consumes, shapes);
        }
        static string WireType(Type type) => type.IsArray ? WireType(type.GetElementType()!) + "[]" : type.IsGenericType
            ? type.Name.Split('`')[0] + "<" + string.Join(",", type.GetGenericArguments().Select(WireType)) + ">" : type.Name;
        static string AttributeValue(CustomAttributeTypedArgument value) => value.Value switch
        {
            Type type => WireType(type),
            IEnumerable<CustomAttributeTypedArgument> items => "[" + string.Join(",", items.Select(AttributeValue)) + "]",
            null => "null",
            IFormattable formatted => formatted.ToString(null, System.Globalization.CultureInfo.InvariantCulture),
            _ => value.Value.ToString()!
        };
        static string Shape(Type type, int depth = 0, HashSet<Type>? parents = null)
        {
            var nullable = Nullable.GetUnderlyingType(type);
            if (nullable != null) return Shape(nullable, depth, parents) + "?";
            if (type.IsEnum) return WireType(type) + "[" + string.Join(",", Enum.GetNames(type).Select(n => n + "=" + Convert.ToInt64(Enum.Parse(type, n)))) + "]";
            if (type == typeof(string) || type == typeof(object) || type.IsPrimitive || type.ContainsGenericParameters) return WireType(type);
            if (type.IsArray) return "array<" + Shape(type.GetElementType()!, depth + 1, parents) + ">";
            if (type.IsGenericType && typeof(System.Collections.IEnumerable).IsAssignableFrom(type))
                return WireType(type.GetGenericTypeDefinition()) + "<" + string.Join(",", type.GetGenericArguments().Select(t => Shape(t, depth + 1, parents))) + ">";
            if (type.Namespace?.StartsWith("System", StringComparison.Ordinal) == true || type.Namespace?.StartsWith("Microsoft", StringComparison.Ordinal) == true) return WireType(type);
            parents ??= new HashSet<Type>();
            if (depth > 4 || parents.Contains(type)) return WireType(type);
            var branch = new HashSet<Type>(parents) { type };
            var nullability = new NullabilityInfoContext();
            return WireType(type) + "{" + string.Join(";", type.GetProperties(BindingFlags.Instance | BindingFlags.Public)
                .Where(p => p.GetIndexParameters().Length == 0 && p.GetMethod?.IsPublic == true)
                .OrderBy(p => p.Name).Select(p =>
                {
                    var annotations = p.GetCustomAttributesData().Where(a => a.AttributeType.Namespace != "System.Runtime.CompilerServices")
                        .Select(a => a.AttributeType.Name + "(" + string.Join(",", a.ConstructorArguments.Select(AttributeValue)) + ")" + string.Join(",", a.NamedArguments.OrderBy(n => n.MemberName).Select(n => n.MemberName + "=" + AttributeValue(n.TypedValue)))).Order();
                    var jsonName = p.GetCustomAttributesData().FirstOrDefault(a => a.AttributeType.Name is "JsonPropertyNameAttribute" or "JsonPropertyAttribute")?.ConstructorArguments.FirstOrDefault().Value?.ToString()
                        ?? JsonNamingPolicy.CamelCase.ConvertName(p.Name);
                    return jsonName + ":" + Shape(p.PropertyType, depth + 1, branch) + ":" + nullability.Create(p).ReadState + ":" + string.Join("|", annotations);
                })) + "}";
        }
        static ControllerActionDescriptor[] Discover(Assembly assembly)
        {
            var services = new ServiceCollection(); services.AddLogging();
            services.AddControllers().ConfigureApplicationPartManager(m => { m.ApplicationParts.Clear(); m.ApplicationParts.Add(new AssemblyPart(assembly)); });
            using var provider = services.BuildServiceProvider();
            return provider.GetRequiredService<IActionDescriptorCollectionProvider>().ActionDescriptors.Items.OfType<ControllerActionDescriptor>().ToArray();
        }
        static WebApplication BuildHost(Type[] types)
        {
            var builder = WebApplication.CreateBuilder(new WebApplicationOptions { EnvironmentName = "Testing", ApplicationName = typeof(NoCalls).Assembly.FullName });
            builder.Logging.ClearProviders(); builder.WebHost.UseTestServer();
            builder.Services.AddAuthentication("Regression").AddScheme<AuthenticationSchemeOptions, TestAuthentication>("Regression", _ => { });
            builder.Services.AddAuthorization();
            builder.Services.AddControllers().ConfigureApplicationPartManager(m => { m.ApplicationParts.Clear(); m.ApplicationParts.Add(new AssemblyPart(types[0].Assembly)); m.FeatureProviders.Add(new SelectedTypes(types)); });
            var app = builder.Build(); app.UseRouting(); app.UseAuthentication(); app.UseAuthorization();
            // Stop after actual routing and authorization middleware, before MVC activation/binding or business side effects.
            app.Use(async (context, next) => { if (context.GetEndpoint()?.Metadata.GetMetadata<ControllerActionDescriptor>() == null) { await next(context); return; } context.Response.Headers["X-Regression-Boundary"] = "stopped"; context.Response.StatusCode = 204; });
            app.MapControllers(); return app;
        }
        static string Materialize(string route)
        {
            var pattern = RoutePatternFactory.Parse(route);
            return string.Join("/", pattern.PathSegments.Select(segment => string.Concat(segment.Parts.Select(part => part switch
            {
                RoutePatternLiteralPart literal => literal.Content,
                RoutePatternSeparatorPart separator => separator.Content,
                RoutePatternParameterPart parameter => parameter.ParameterPolicies.Any(p => p.Content?.StartsWith("guid", StringComparison.OrdinalIgnoreCase) == true) ? "22222222-2222-2222-2222-222222222222" : parameter.ParameterPolicies.Any(p => p.Content?.StartsWith("datetime", StringComparison.OrdinalIgnoreCase) == true) ? "2026-01-02" : "17",
                _ => throw new Exception("Unsupported route part")
            }))));
        }
    }
}

public record Contract(string Project, string Route, string[] Verbs, string Action, string[] Parameters, string ReturnType, string[] Responses, string[] Authorization, bool Anonymous, bool RequiresAuthorization, string? Permission, string[] Filters, string[] ContentTypes, string[] Shapes);
public class NoCalls : DispatchProxy { protected override object? Invoke(MethodInfo? method, object?[]? args) => throw new InvalidOperationException("Unexpected business call: " + method?.Name); }
class SelectedTypes(Type[] types) : IApplicationFeatureProvider<ControllerFeature> { public void PopulateFeature(IEnumerable<ApplicationPart> parts, ControllerFeature feature) { for (int i = feature.Controllers.Count - 1; i >= 0; i--) if (!types.Contains(feature.Controllers[i].AsType())) feature.Controllers.RemoveAt(i); } }
class TestAuthentication(IOptionsMonitor<AuthenticationSchemeOptions> options, ILoggerFactory logger, UrlEncoder encoder) : AuthenticationHandler<AuthenticationSchemeOptions>(options, logger, encoder)
{
    protected override Task<AuthenticateResult> HandleAuthenticateAsync()
    {
        if (!Request.Headers.TryGetValue("X-Regression-User", out var actor))
            return Task.FromResult(AuthenticateResult.NoResult());

        ClaimsIdentity identity = new([new Claim(ClaimTypes.UserData, "22222222-2222-2222-2222-222222222222")], Scheme.Name);
        if (actor == "admin") identity.AddClaim(new Claim(ClaimTypes.Role, "Admin"));
        return Task.FromResult(AuthenticateResult.Success(new AuthenticationTicket(new ClaimsPrincipal(identity), Scheme.Name)));
    }
}

