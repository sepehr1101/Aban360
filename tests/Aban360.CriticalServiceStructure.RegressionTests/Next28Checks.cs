using System.Diagnostics;
using System.Text.Json;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

internal static class Next28Checks
{
    const string Folder = "tests/Aban360.CriticalServiceStructure.RegressionTests/Next28Baseline/";
    // Earlier batches are checked against this batch's verified input. Run() separately
    // proves that those exact inputs still lead to the current production source.
    internal static string PriorSource(string path)
    {
        string normalized = path.Replace('\\', '/').TrimStart('.', '/');
        string salesReportsPrior = SalesReportsChecks.PriorSource(path);
        if (salesReportsPrior != path) return salesReportsPrior;
        // Later CollectBills consolidation has its own full source/runtime equivalence
        // suite. Earlier waves continue to verify against its frozen input.
        const string collectBillsSnapshots = "tests/Aban360.CollectBillsConsolidation.RegressionTests/Snapshots/";
        if (File.Exists(collectBillsSnapshots + "manifest.json"))
        {
            using var manifest = JsonDocument.Parse(File.ReadAllText(collectBillsSnapshots + "manifest.json"));
            foreach (var entry in manifest.RootElement.EnumerateArray())
                if (entry.GetProperty("Path").GetString() == normalized)
                    return collectBillsSnapshots + entry.GetProperty("Snapshot").GetString();
        }
        var consumers = JsonSerializer.Deserialize<Consumer[]>(File.ReadAllText(Folder + "consumers.json"))!;
        var consumer = consumers.SingleOrDefault(c => c.Path == normalized);
        if (consumer is not null) return consumer.Baseline;
        var operations = JsonSerializer.Deserialize<Operation[]>(File.ReadAllText(Folder + "operations.json"))!;
        var operation = operations.SingleOrDefault(o => o.Source == normalized);
        return operation is null ? path : Folder + operation.Name + ".txt";
    }
    internal static void Run()
    {
        if (File.Exists(SalesReportsChecks.Folder + "operations.json")) SalesReportsChecks.Run();
        if (File.Exists(CompactChecks.Folder + "operations.json")) CompactChecks.Run();
        var operations = JsonSerializer.Deserialize<Operation[]>(File.ReadAllText(Folder + "operations.json"))!;
        var consumers = JsonSerializer.Deserialize<Consumer[]>(File.ReadAllText(Folder + "consumers.json"))!;
        int checks = 0;
        void Check(bool condition, string message) { if (!condition) throw new Exception(message); checks++; }
        CompilationUnitSyntax Read(string path)
        {
            string source = CompactChecks.CurrentSource(CompactChecks.PriorSource(path));
            // Confirmation mapping was refactored after consolidation. Verify the frozen
            // consolidation input here; compare the unchanged live operations below.
            if (Path.GetFileName(source) == "RequestFinalizationService.cs")
                return ConsolidationRevision.ReadAt("052f5bbff1aef3bd06c0bec8171fa4f06d1e6184", source);
            // Pricing and workflow subsequently acquired sewage validation and revised status rules.
            // Keep the original operation-equivalence comparison at the layer merge.
            return Path.GetFileName(source) is "CalculationRequestPricingService.cs" or "CalculationRequestWorkflowService.cs" or "RequestDisplayService.cs"
                ? ConsolidationRevision.ReadAt(ConsolidationRevision.LayerMerge, source)
                : CSharpSyntaxTree.ParseText(File.ReadAllText(source)).GetCompilationUnitRoot();
        }
        string Tokens(SyntaxNode node) => string.Join("|", node.DescendantTokens().Select(t => t.RawKind + ":" + t.Text));
        string ReadBaselineRevision(string path)
        {
            var start = new ProcessStartInfo("git") { RedirectStandardOutput = true, RedirectStandardError = true, UseShellExecute = false, StandardOutputEncoding = System.Text.Encoding.UTF8 };
            start.ArgumentList.Add("show"); start.ArgumentList.Add("ab1d78d3395ba69e174b18f98b0f59d07dd64cdf:" + ConsolidationRevision.HistoricalPath(path));
            using var process = Process.Start(start)!;
            string result = process.StandardOutput.ReadToEnd(); process.WaitForExit();
            Check(process.ExitCode == 0, "Cannot read baseline: " + path); return result;
        }
        Check(operations.Length == 39 && operations.Select(o => o.Number).Distinct().Count() == 28, "Incomplete selection");
        Check(!operations.Any(o => o.Number is 97 or 100), "Excluded capability was selected");
        foreach (var group in operations.GroupBy(o => o.Output))
        {
            var service = Read(group.Key).DescendantNodes().OfType<ClassDeclarationSyntax>().Single();
            int expectedMethods = 0;
            foreach (var op in group)
            {
                var original = Read(Folder + op.Name + ".txt").DescendantNodes().OfType<ClassDeclarationSyntax>().Single();
                var committed = CSharpSyntaxTree.ParseText(ReadBaselineRevision(op.Source)).GetRoot().DescendantNodes().OfType<ClassDeclarationSyntax>().Single();
                Check(Tokens(original) == Tokens(committed), "Frozen source differs from the pre-consolidation revision: " + op.Source);
                var rename = new Rename(op.Names);
                foreach (var method in original.Members.OfType<MethodDeclarationSyntax>())
                {
                    var expected = (MethodDeclarationSyntax)rename.Visit(method)!;
                    if (op.Name == "RequestCofirmeHandler")
                    {
                        expected = ExpectedConfirmation(expected, method.Identifier.ValueText);
                    }
                    if (op.Name == "CalculationRequestDisplayHandler" && method.Identifier.ValueText == "Handle")
                    {
                        // 88a495370 added the tracking ID to the report header.
                        ImplicitObjectCreationExpressionSyntax header = expected.DescendantNodes()
                            .OfType<ImplicitObjectCreationExpressionSyntax>().Single();
                        expected = expected.ReplaceNode(header, header.WithArgumentList(header.ArgumentList.AddArguments(
                            SyntaxFactory.Argument(SyntaxFactory.ParseExpression("trackingInfo.TrackId")))));
                    }
                    if (op.Name == "RemoveBillHandler" && method.Identifier.ValueText == "ExecSql")
                    {
                        // 88a495370 corrected the command used to persist removed bills.
                        expected = (MethodDeclarationSyntax)new Rename(new Dictionary<string, string>
                        {
                            ["RemovedBillCommandService"] = "RemoveBillCommandService"
                        }).Visit(expected)!;
                    }
                    if (op.Name == "SetBillIdHandler")
                    {
                        // The assignment is deliberately no longer equivalent to the unsafe legacy implementation.
                        // Preserve the public signature; dedicated assignment fixtures verify the new behavior.
                        MethodDeclarationSyntax assignment = service.Members.OfType<MethodDeclarationSyntax>().Single(m => m.Identifier.ValueText == expected.Identifier.ValueText);
                        if (method.Identifier.ValueText == "Handle")
                            Check(Tokens(assignment.ParameterList) == Tokens(expected.ParameterList) && Tokens(assignment.ReturnType) == Tokens(expected.ReturnType), "BillId assignment contract changed");
                        else
                            Check(assignment.Modifiers.Any(SyntaxKind.PrivateKeyword), "Assignment formatting must remain private");
                        expectedMethods++;
                        continue;
                    }
                    var actual = service.Members.OfType<MethodDeclarationSyntax>().Single(m => m.Identifier.ValueText == expected.Identifier.ValueText && Tokens(m.ParameterList) == Tokens(expected.ParameterList));
                    Check(Tokens(expected) == Tokens(actual), "Operation changed: " + op.Name + "." + method.Identifier);
                    expectedMethods++;
                }
                // The existing Variab split narrowed this dependency to operation validation.
                TypeSyntax ExpectedDependency(TypeSyntax type) =>
                    op.Name == "RemoveBillHandler" && type is IdentifierNameSyntax { Identifier.ValueText: "IVariabService" }
                        ? SyntaxFactory.IdentifierName("IVariabOperationValidationService") : type;
                foreach (var field in original.Members.OfType<FieldDeclarationSyntax>())
                {
                    var expected = (FieldDeclarationSyntax)rename.Visit(field)!;
                    expected = expected.WithDeclaration(expected.Declaration.WithType(ExpectedDependency(expected.Declaration.Type)));
                    Check(service.Members.OfType<FieldDeclarationSyntax>().Any(f => Tokens(f) == Tokens(expected)), "Field or initializer changed: " + op.Name + "." + field);
                }
                foreach (var nested in original.Members.OfType<BaseTypeDeclarationSyntax>())
                    Check(service.Members.OfType<BaseTypeDeclarationSyntax>().Any(n => Tokens(n) == Tokens(rename.Visit(nested)!)), "Nested type changed: " + op.Name);
                var beforeCtor = original.Members.OfType<ConstructorDeclarationSyntax>().SingleOrDefault();
                var afterCtor = service.Members.OfType<ConstructorDeclarationSyntax>().Single();
                var ctorNames = new Dictionary<string, string>(op.Names);
                foreach (var parameter in beforeCtor?.ParameterList.Parameters ?? default)
                    ctorNames[parameter.Identifier.ValueText] = afterCtor.ParameterList.Parameters.Single(p => Tokens(p.Type!) == Tokens(ExpectedDependency(parameter.Type!))).Identifier.ValueText;
                var ctorRename = new Rename(ctorNames);
                foreach (var statement in beforeCtor?.Body?.Statements ?? default)
                    Check(afterCtor.Body!.Statements.Any(s => Tokens(s) == Tokens(ctorRename.Visit(statement)!)), "Constructor guard/assignment lost: " + op.Name);
                if (beforeCtor?.Initializer is not null)
                    Check(afterCtor.Initializer is not null && Tokens(afterCtor.Initializer) == Tokens(ctorRename.Visit(beforeCtor.Initializer)!), "Base constructor changed: " + op.Name);
                if (op.Number is 71 or 87)
                {
                    var adapter = Read(op.Source).DescendantNodes().OfType<ClassDeclarationSyntax>().Single();
                    var forwards = op.Number == 71
                        ? new Dictionary<string, string> { ["Handle"] = "_service.UpdateUsersInRoleAsync(roleId, cancellationToken)" }
                        : new Dictionary<string, string> { ["Handle"] = "_service.MeterReadingDetailSendSmsAsync(latestFlowId, userId, cancellationToken)", ["CreateJob"] = "_service.MeterReadingDetailSendSmsCreateJob(firstFlowId, userId)", ["SendSms"] = "_service.MeterReadingDetailSendSmsSendSms(newSmsFlowId, userId)" };
                    Check(adapter.Members.OfType<MethodDeclarationSyntax>().Count() == forwards.Count && adapter.Members.OfType<FieldDeclarationSyntax>().Single().Declaration.Type.ToString() == "I" + op.Service, "Legacy Hangfire adapter contains operation logic");
                    foreach (var forward in forwards)
                    {
                        var forwarded = adapter.Members.OfType<MethodDeclarationSyntax>().Single(m => m.Identifier.ValueText == forward.Key);
                        var legacyMethod = original.Members.OfType<MethodDeclarationSyntax>().Single(m => m.Identifier.ValueText == forward.Key);
                        Check(forwarded.ExpressionBody?.Expression.ToString() == forward.Value, "Legacy Hangfire forwarding changed: " + forward.Key);
                        Check(Tokens(forwarded.ParameterList) == Tokens(legacyMethod.ParameterList) && Tokens(forwarded.ReturnType) == Tokens(legacyMethod.ReturnType) && string.Join("|", forwarded.AttributeLists.Select(Tokens)) == string.Join("|", legacyMethod.AttributeLists.Select(Tokens)), "Legacy Hangfire signature/retry metadata changed: " + forward.Key);
                    }
                    Check(Tokens(Read(op.ContractSource)) == Tokens(CSharpSyntaxTree.ParseText(ReadBaselineRevision(op.ContractSource)).GetRoot()), "Persisted Hangfire contract changed");
                }
                else Check(!File.Exists(CompactChecks.CurrentSource(op.Source)) &&
                    !File.Exists(CompactChecks.CurrentSource(op.ContractSource)), "Legacy production declaration remains: " + op.Name);
            }
            if (service.Identifier.ValueText == "RequestFinalizationService")
            {
                ClassDeclarationSyntax liveService = CSharpSyntaxTree.ParseText(File.ReadAllText(CompactChecks.CurrentSource(group.Key)))
                    .GetCompilationUnitRoot().DescendantNodes().OfType<ClassDeclarationSyntax>().Single();
                string[] publicMethods = service.Members.OfType<MethodDeclarationSyntax>().Where(m => m.Modifiers.Any(SyntaxKind.PublicKeyword))
                    .Select(m => m.Identifier.ValueText + Tokens(m.ReturnType) + Tokens(m.ParameterList)).OrderBy(m => m).ToArray();
                string[] livePublicMethods = liveService.Members.OfType<MethodDeclarationSyntax>().Where(m => m.Modifiers.Any(SyntaxKind.PublicKeyword))
                    .Select(m => m.Identifier.ValueText + Tokens(m.ReturnType) + Tokens(m.ParameterList)).OrderBy(m => m).ToArray();
                Check(publicMethods.SequenceEqual(livePublicMethods), "Finalization public contract changed");
                ConstructorDeclarationSyntax previousConstructor = service.Members.OfType<ConstructorDeclarationSyntax>().Single();
                ConstructorDeclarationSyntax expectedConstructor = previousConstructor
                    .AddParameterListParameters(SyntaxFactory.ParseParameterList("(IKartQueryService kartQueryService)").Parameters.Single())
                    .WithBody(previousConstructor.Body!.AddStatements(
                        SyntaxFactory.ParseStatement("_kartQueryService = kartQueryService;"),
                        SyntaxFactory.ParseStatement("_kartQueryService.NotNull(nameof(kartQueryService));")));
                Check(Tokens(expectedConstructor) ==
                    Tokens(liveService.Members.OfType<ConstructorDeclarationSyntax>().Single()), "Finalization constructor changed");
                string[] removedStatusFields = ["_amountConfirmedStatusId", "_amountIsConfirmedStatus", "_calculationConfirmedStatus"];
                Check(service.Members.OfType<FieldDeclarationSyntax>()
                    .Where(field => !field.Declaration.Variables.Any(variable => removedStatusFields.Contains(variable.Identifier.ValueText)))
                    .Select(Tokens).SequenceEqual(
                    liveService.Members.OfType<FieldDeclarationSyntax>()
                        .Where(field => Tokens(field) != Tokens(SyntaxFactory.ParseMemberDeclaration("private readonly IKartQueryService _kartQueryService;")!))
                        .Select(Tokens)), "Finalization fields changed");
                foreach ((string before, string after) in new (string, string)[]
                {
                    ("RequestCofirmeGetCustomerInsertDto", "CreateSaleCustomer"),
                    ("RequestCofirmeGetCustomerUpdateDto", "CreateExistingCustomerSnapshot"),
                    ("AmountRequestConfirmExecuteSqlCommand", "PersistAmountConfirmationAsync"),
                    ("SetBillIdAsync", "SetBillIdAsync"),
                    ("SetBillIdGetCustomerNumber", "SetBillIdGetCustomerNumber"),
                    ("TrySendEquipmentPurchaseSmsAsync", "TrySendEquipmentPurchaseSmsAsync"),
                    ("BuildEquipmentPurchaseLinkAsync", "BuildEquipmentPurchaseLinkAsync"),
                    ("GetPackId", "GetPackId")
                })
                {
                    MethodDeclarationSyntax previous = service.Members.OfType<MethodDeclarationSyntax>().Single(m => m.Identifier.ValueText == before);
                    MethodDeclarationSyntax current = liveService.Members.OfType<MethodDeclarationSyntax>().Single(m => m.Identifier.ValueText == after);
                    Check(Tokens(previous.Body!) == Tokens(current.Body!), "Unchanged finalization operation modified: " + after);
                }
                // Only flatten the using scopes and replace the two status writes with guarded writes.
                BlockSyntax previousPersistence = service.Members.OfType<MethodDeclarationSyntax>()
                    .Single(m => m.Identifier.ValueText == "RequestCofirmeExecSql").Body!;
                UsingStatementSyntax connectionScope = previousPersistence.Statements.OfType<UsingStatementSyntax>().Single();
                BlockSyntax connectionBody = (BlockSyntax)connectionScope.Statement;
                UsingStatementSyntax transactionScope = connectionBody.Statements.OfType<UsingStatementSyntax>().Single();
                BlockSyntax transactionBody = (BlockSyntax)transactionScope.Statement;
                List<StatementSyntax> expectedPersistence = previousPersistence.Statements
                    .Where(statement => statement != connectionScope)
                    .Select(statement => statement.ToString() == "int archMemRecordId = 0;"
                        ? SyntaxFactory.ParseStatement("int archMemRecordId;") : statement).ToList();
                expectedPersistence.Add(SyntaxFactory.ParseStatement("using " + connectionScope.Declaration + ";"));
                expectedPersistence.AddRange(connectionBody.Statements.Where(statement => statement != transactionScope));
                expectedPersistence.Add(SyntaxFactory.ParseStatement("using " + transactionScope.Declaration + ";"));
                expectedPersistence.AddRange(transactionBody.Statements.Select(statement => statement.ToString() switch
                {
                    "await moshtrakCommandService.UpdateSabt(moshtrakUpdateDto, dbName);" =>
                        SyntaxFactory.ParseStatement("await moshtrakCommandService.RegisterForFinalizationAsync(moshtrakUpdateDto, dbName, trackNumber, zoneId);"),
                    "await trackingCommandService.UpdateIsConsiderdLatest(trackNumber, true);" =>
                        SyntaxFactory.ParseStatement("await trackingCommandService.MarkLatestForFinalizationAsync(trackingInfo);"),
                    _ => statement
                }));
                BlockSyntax livePersistence = liveService.Members.OfType<MethodDeclarationSyntax>()
                    .Single(m => m.Identifier.ValueText == "PersistConfirmationAsync").Body!;
                Check(Tokens(SyntaxFactory.Block(expectedPersistence)) == Tokens(livePersistence), "Finalization SQL order or transaction scope changed unexpectedly");
                foreach (string helper in new[] { "TrySendEquipmentPurchaseSmsAsync", "BuildEquipmentPurchaseLinkAsync", "GetPackId" })
                {
                    MethodDeclarationSyntax method = service.Members.OfType<MethodDeclarationSyntax>().Single(m => m.Identifier.ValueText == helper);
                    Check(method.Modifiers.Any(SyntaxKind.PrivateKeyword), "Unexpected public confirmation helper: " + helper);
                    expectedMethods++;
                }
                MethodDeclarationSyntax sms = service.Members.OfType<MethodDeclarationSyntax>().Single(m => m.Identifier.ValueText == "TrySendEquipmentPurchaseSmsAsync");
                Check(sms.DescendantNodes().OfType<VariableDeclaratorSyntax>().Any(v => v.Identifier.ValueText == "mobile" &&
                    v.Initializer?.Value.ToString() == "moshtrakInfo.NotificationMobile"), "Equipment SMS recipient changed");
                Check(sms.DescendantNodes().OfType<InvocationExpressionSyntax>().Single(i => i.Expression.ToString() == "_smsOldHandler.Send")
                    .ArgumentList.Arguments.First().ToString() == "mobile", "Equipment SMS must use the notification mobile");
            }
            Check(service.Members.OfType<MethodDeclarationSyntax>().Count() == expectedMethods, "Unexpected service methods: " + group.Key);
            var contract = Read(group.Key).DescendantNodes().OfType<InterfaceDeclarationSyntax>().Single();
            Check(contract.Members.Count == service.Members.OfType<MethodDeclarationSyntax>().Count(m => m.Modifiers.Any(SyntaxKind.PublicKeyword)), "Contract count mismatch: " + group.Key);
        }
        var general = Read(operations.Single(o => o.Number == 98).Output).DescendantNodes().OfType<ClassDeclarationSyntax>().Single();
        var generalCtor = general.Members.OfType<ConstructorDeclarationSyntax>().Single();
        Check(generalCtor.ParameterList.Parameters.Any(p => p.Type!.ToString() == "IMoshtrakService") && generalCtor.Body!.Statements.Any(s => s.ToString() == "_moshtrakService = moshtrakService;") && generalCtor.Body.Statements.Any(s => s.ToString() == "_moshtrakService.NotNull(nameof(moshtrakService));"), "GeneralInformation dependency correction missing");
        var byContract = operations.ToDictionary(o => o.Contract);
        foreach (var consumer in consumers)
        {
            var original = Read(consumer.Baseline);
            Check(Tokens(original) == Tokens(CSharpSyntaxTree.ParseText(ReadBaselineRevision(consumer.Path)).GetRoot()), "Consumer snapshot differs from the pre-consolidation revision: " + consumer.Path);
            var rename = new ConsumerRename(byContract);
            if (Path.GetFileName(consumer.Path) == "MeterFlowRemoveController.cs")
            {
                Check(!File.Exists(consumer.Path), "Legacy meter-flow removal controller remains");
                ClassDeclarationSyntax former = original.DescendantNodes().OfType<ClassDeclarationSyntax>().Single();
                MethodDeclarationSyntax expectedRemoval = ((ClassDeclarationSyntax)rename.Visit(former)!).Members
                    .OfType<MethodDeclarationSyntax>().Single();
                expectedRemoval = (MethodDeclarationSyntax)new Rename(new Dictionary<string, string>
                {
                    ["_meterReadingFileRemoveHandler"] = "_meterReadingFileRemovalService"
                }).Visit(expectedRemoval)!;
                CompilationUnitSyntax replacement = Read(consumer.Path.Replace("Commands/MeterFlowRemoveController.cs", "MeterFlowController.cs", StringComparison.Ordinal));
                ClassDeclarationSyntax replacementController = replacement.DescendantNodes().OfType<ClassDeclarationSyntax>().Single();
                Check(former.AttributeLists.Select(Tokens).SequenceEqual(replacementController.AttributeLists.Select(Tokens)), "Meter-flow removal route prefix changed");
                Check(Tokens(expectedRemoval) == Tokens(replacementController.Members.OfType<MethodDeclarationSyntax>()
                    .Single(method => method.Identifier.ValueText == "RemoveFile")), "Meter-flow removal action changed");
                continue;
            }
            var actual = Read(consumer.Path);
            foreach (var cls in original.DescendantNodes().OfType<ClassDeclarationSyntax>())
            {
                var expected = rename.Visit(cls)!;
                if (consumer.Path == "Aban360.BrdigeApi/Controllers/V1/ServiceLinkController.cs")
                    expected = new Rename(new Dictionary<string, string>
                    {
                        ["_c0_serviceLinkInquiryDetailHandler"] = "_serviceLinkInquiryDetailHandler",
                        ["c0_serviceLinkInquiryDetailHandler"] = "serviceLinkInquiryDetailHandler",
                        ["_c1_serviceLinkInstallmentHandler"] = "_serviceLinkInstallmentHandler",
                        ["c1_serviceLinkInstallmentHandler"] = "serviceLinkInstallmentHandler",
                        ["_c6_paymentInquiryHandler"] = "_paymentInquiryHandler",
                        ["c6_paymentInquiryHandler"] = "paymentInquiryHandler",
                        ["_c8_connectDisconnectSetResultHandler"] = "_connectDisconnectSetResultHandler",
                        ["c8_connectDisconnectSetResultHandler"] = "connectDisconnectSetResultHandler",
                        ["_c8_successfullyDone"] = "_successfullyDone",
                        ["_c8_disconnectState"] = "_disconnectState",
                        ["_c8_connectState"] = "_connectState",
                    }).Visit(expected)!;
                if (cls.Identifier.ValueText == "CalculationRequestController")
                {
                    expected = ConsolidateWorkflow((ClassDeclarationSyntax)expected);
                    MethodDeclarationSyntax confirmation = expected.DescendantNodes().OfType<MethodDeclarationSyntax>()
                        .Single(method => method.Identifier.ValueText == "CalculationConfirm");
                    // The confirmation response now includes the server-side service group.
                    MethodDeclarationSyntax reviewed = (MethodDeclarationSyntax)SyntaxFactory.ParseMemberDeclaration(
                        confirmation.ToString()
                            .Replace("ApiResponseEnvelope<SetCalculationRequestInputDto>", "ApiResponseEnvelope<SetCalculationRequestOutputDto>")
                            .Replace("await _calculationRequestWorkflowService.CalculationRequestConfirmAsync(inputDto, userCode, cancellationToken);",
                                "SetCalculationRequestOutputDto result = await _calculationRequestWorkflowService.CalculationRequestConfirmAsync(inputDto, userCode, cancellationToken);")
                            .Replace("return Ok(inputDto);", "return Ok(result);"))!;
                    expected = expected.ReplaceNode(confirmation, reviewed);
                }
                if (cls.Identifier.ValueText == "GenerateBillController")
                {
                    MethodDeclarationSyntax now = expected.DescendantNodes().OfType<MethodDeclarationSyntax>()
                        .Single(method => method.Identifier.ValueText == "GetInstantly");
                    TryStatementSyntax attempt = now.Body!.Statements.OfType<TryStatementSyntax>().Single();
                    TryStatementSyntax guards = (TryStatementSyntax)SyntaxFactory.ParseStatement("""
                        try { }
                        catch (BillIssuanceDisabledException) { throw; }
                        catch (IdempotentOperationInProgressException exception)
                        {
                            return Conflict(new ApiResponseEnvelope<NowGenerateBillOutputDto>(
                                StatusCodes.Status409Conflict, null, errors: [new ApiError(exception.Message, StatusCodes.Status409Conflict)]));
                        }
                        """);
                    AttributeListSyntax conflict = SyntaxFactory.ParseMemberDeclaration(
                        "[ProducesResponseType(typeof(ApiResponseEnvelope<NowGenerateBillOutputDto>), StatusCodes.Status409Conflict)] void Action() {}")!.AttributeLists.Single();
                    expected = expected.ReplaceNode(now, now.ReplaceNode(attempt,
                        attempt.WithCatches(attempt.Catches.InsertRange(0, guards.Catches)))
                        .WithAttributeLists(now.AttributeLists.Insert(3, conflict)));
                }
                if (cls.Identifier.ValueText == "MeterFlowService")
                {
                    AssignmentExpressionSyntax season = expected.DescendantNodes().OfType<AssignmentExpressionSyntax>()
                        .Single(assignment => Tokens(assignment.Left) == Tokens(SyntaxFactory.ParseExpression("s.ZaribFasl")));
                    expected = expected.ReplaceNode(season, season.WithRight(SyntaxFactory.ParseExpression(
                        "meterReading.CurrentCounterStateCode is (int)CounterStateCodeEnum.Close or (int)CounterStateCodeEnum.Block ? 0 : (decimal)meterReading.ZaribFasl")));
                    ClassDeclarationSyntax meterFlow = (ClassDeclarationSyntax)expected;
                    // Billing discount storage is a reviewed change after the consolidation.
                    // Keep the historical comparison for signatures and every other method body.
                    MethodDeclarationSyntax[] reviewedBodies = Read(Folder + "MeterFlowService.DiscountStorage.cs.txt")
                        .DescendantNodes().OfType<MethodDeclarationSyntax>().ToArray();
                    expected = meterFlow.ReplaceNodes(
                        reviewedBodies.Select(reviewed => meterFlow.Members.OfType<MethodDeclarationSyntax>()
                            .Single(method => method.Identifier.ValueText == reviewed.Identifier.ValueText)),
                        (method, _) => method.WithBody(reviewedBodies.Single(reviewed =>
                            reviewed.Identifier.ValueText == method.Identifier.ValueText).Body));
                    ClassDeclarationSyntax flow = (ClassDeclarationSyntax)expected;
                    ConstructorDeclarationSyntax ctor = flow.Members.OfType<ConstructorDeclarationSyntax>().Single();
                    ConstructorDeclarationSyntax configured = ctor.AddParameterListParameters(
                        SyntaxFactory.Parameter(SyntaxFactory.Identifier("billIssuanceSettings"))
                            .WithType(SyntaxFactory.IdentifierName("IBillIssuanceSettingsService")))
                        .WithBody(ctor.Body!.WithStatements(ctor.Body.Statements.Insert(0,
                            SyntaxFactory.ParseStatement("_billIssuanceSettings = billIssuanceSettings;"))));
                    flow = flow.WithMembers(flow.Members.Replace(ctor, configured).Insert(flow.Members.IndexOf(ctor),
                        SyntaxFactory.ParseMemberDeclaration("private readonly IBillIssuanceSettingsService _billIssuanceSettings;")!));
                    MethodDeclarationSyntax confirm = flow.Members.OfType<MethodDeclarationSyntax>()
                        .Single(m => m.Identifier.ValueText == "CalculationConfirmationAsync");
                    expected = flow.ReplaceNode(confirm, confirm.WithBody(confirm.Body!.WithStatements(
                        confirm.Body.Statements.Insert(0, SyntaxFactory.ParseStatement(
                            "await _billIssuanceSettings.EnsureEnabledAsync(isBatch: true, cancellationToken);")))));
                }
                expected = ApplyReviewedPostOnlyActions((ClassDeclarationSyntax)expected);
                var current = actual.DescendantNodes().OfType<ClassDeclarationSyntax>().Single(c => c.Identifier.ValueText == cls.Identifier.ValueText);
                Check(Tokens(expected) == Tokens(current), "Consumer behavior/metadata changed: " + consumer.Path);
            }
        }
        Console.WriteLine($"Next28: {checks} source checks passed across 28 services, 39 active handlers and {consumers.Length} consumers.");
    }
    static ClassDeclarationSyntax ApplyReviewedPostOnlyActions(ClassDeclarationSyntax controller)
    {
        // 354e64d0f removed GET from these actions while retaining their POST contract.
        string[] actions = controller.Identifier.ValueText switch
        {
            "InvoiceTogetherCreateController" => ["Create"],
            "BillReadingListController" => ["GetAll"],
            "GeneratePaymentIdController" => ["GeneratePaymentId"],
            "InvalidPaymentIdController" or "CustomerGetByBillIdController" => ["Get"],
            "JudicalNoticeController" => ["GetCommandSti", "SetResult"],
            "CalculationRequestController" => ["CalculationDisplay"],
            "GenerateBillController" => ["Calculation", "FreeCalculation"],
            "AssessmentGetByZoneIdController" => ["GetAssessmentByZoneId"],
            "ServiceLinkController" => ["InquaryDetail", "ManualRegister", "checkPay"],
            _ => []
        };
        IEnumerable<MethodDeclarationSyntax> methods = controller.Members.OfType<MethodDeclarationSyntax>()
            .Where(method => actions.Contains(method.Identifier.ValueText));
        return controller.ReplaceNodes(methods, (original, rewritten) => rewritten.WithAttributeLists(
            SyntaxFactory.List(original.AttributeLists.Select(list => list.WithAttributes(
                list.Attributes.Aggregate(list.Attributes, (attributes, attribute) =>
                    attribute.Name.ToString() == "HttpGet" ? attributes.Remove(attribute) : attributes))))));
    }
    static ClassDeclarationSyntax ConsolidateWorkflow(ClassDeclarationSyntax cls)
    {
        var names = new Dictionary<string, string>
        {
            ["_reCalculationRequestHandler"] = "_calculationRequestWorkflowService",
            ["_calculationRequestDisplayHandler"] = "_calculationRequestWorkflowService",
            ["_calculationRequestConfirmHandler"] = "_calculationRequestWorkflowService",
            ["reCalculationRequestHandler"] = "calculationRequestWorkflowService",
            ["calculationRequestDisplayHandler"] = "calculationRequestWorkflowService",
            ["calculationRequestConfirmHandler"] = "calculationRequestWorkflowService"
        };
        var updated = (ClassDeclarationSyntax)new Rename(names).Visit(cls)!;
        bool found = false;
        var members = new List<MemberDeclarationSyntax>();
        foreach (var member in updated.Members)
        {
            if (member is FieldDeclarationSyntax field && field.Declaration.Type.ToString() == "ICalculationRequestWorkflowService")
            {
                if (found) continue;
                found = true;
            }
            if (member is ConstructorDeclarationSyntax ctor)
            {
                string Tokens(SyntaxNode node) => string.Join("|", node.DescendantTokens().Select(t => t.RawKind + ":" + t.Text));
                members.Add(ctor.WithParameterList(ctor.ParameterList.WithParameters(SyntaxFactory.SeparatedList(ctor.ParameterList.Parameters.DistinctBy(p => p.Identifier.ValueText))))
                    .WithBody(ctor.Body!.WithStatements(SyntaxFactory.List(ctor.Body.Statements.DistinctBy(Tokens)))));
            }
            else members.Add(member);
        }
        return updated.WithMembers(SyntaxFactory.List(members));
    }
    internal sealed record Operation(int Number, string Name, string Source, string Contract, string ContractSource, string Output, string Service, string Namespace, Dictionary<string, string> Names);
    sealed record Consumer(string Path, string Baseline);
    private static MethodDeclarationSyntax ExpectedConfirmation(MethodDeclarationSyntax method, string originalName)
    {
        // Keep the full token comparison, including the transfer inside the transaction and SMS after it.
        string source = method.ToString();
        string expected = originalName switch
        {
            "Handle" => source.Replace("inputDto.TrackNumber, moshtrakInfo.ZoneId, isSale);", """
                trackingInfo, moshtrakInfo, isSale);
                if (isSale && moshtrakInfo.HasBroker)
                {
                    await TrySendEquipmentPurchaseSmsAsync(trackingInfo, moshtrakInfo);
                }
                """),
            "ExecSql" => source
                .Replace("int trackNumber, int zoneId, bool isSale", "TrackingOutputDto trackingInfo, MoshtrakOutputDto moshtrakInfo, bool isSale")
                .Replace("string dbName = GetDbName(zoneId);", """
                    int trackNumber = trackingInsertDto.TrackNumber;
                    int zoneId = moshtrakInfo.ZoneId;
                    string dbName = GetDbName(zoneId);
                    """)
                .Replace("await opLogCommandService.Insert(opLogText, appUser);", """
                    KartCommandService kartCommandService = new(connection, transaction);
                    await kartCommandService.FinalizeRequestAsync(dbName, trackingInfo, moshtrakInfo);
                    await opLogCommandService.Insert(opLogText, appUser);
                    """),
            "Validate" => source.Replace("_requestConfirmStatusId", "_amountConfirmedStatusId")
                .Replace("ExceptionLiterals.InvalidStatusId", "\"پرونده در وضعیت «تأیید مبلغ شده» نیست. جزئیات را در بخش پیگیری درخواست مشاهده نمایید.\""),
            _ => source
        };
        return expected == source ? method : (MethodDeclarationSyntax)SyntaxFactory.ParseMemberDeclaration(expected)!;
    }

    sealed class Rename(Dictionary<string, string> names) : CSharpSyntaxRewriter
    {
        public override SyntaxNode? VisitMemberAccessExpression(MemberAccessExpressionSyntax node) => node.Expression is ThisExpressionSyntax ? base.VisitMemberAccessExpression(node) : node.WithExpression((ExpressionSyntax)Visit(node.Expression)!).WithName(node.Name);
        public override SyntaxToken VisitToken(SyntaxToken token) => token.IsKind(SyntaxKind.IdentifierToken) && names.TryGetValue(token.ValueText, out var name) ? SyntaxFactory.Identifier(token.LeadingTrivia, name, token.TrailingTrivia) : base.VisitToken(token);
    }
    sealed class ConsumerRename(Dictionary<string, Operation> operations) : CSharpSyntaxRewriter
    {
        Dictionary<string, string> fields = new();
        public override SyntaxNode? VisitClassDeclaration(ClassDeclarationSyntax node)
        {
            fields = node.Members.OfType<FieldDeclarationSyntax>().Where(f => operations.ContainsKey(f.Declaration.Type.ToString())).SelectMany(f => f.Declaration.Variables.Select(v => (Name: v.Identifier.ValueText, Method: operations[f.Declaration.Type.ToString()].Names["Handle"]))).ToDictionary(x => x.Name, x => x.Method);
            return base.VisitClassDeclaration(node);
        }
        public override SyntaxNode? VisitMemberAccessExpression(MemberAccessExpressionSyntax node) => node.Name.Identifier.ValueText == "Handle" && fields.TryGetValue(node.Expression.ToString(), out var name) ? base.VisitMemberAccessExpression(node.WithName(SyntaxFactory.IdentifierName(name))) : base.VisitMemberAccessExpression(node);
        public override SyntaxNode? VisitIdentifierName(IdentifierNameSyntax node) => operations.TryGetValue(node.Identifier.ValueText, out var op) ? node.WithIdentifier(SyntaxFactory.Identifier("I" + op.Service)) : base.VisitIdentifierName(node);
    }
}
