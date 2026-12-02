using System.Text.Json;
using YamlDotNet.Serialization;

if (args is ["--legacy-review-regressions"])
    return LegacyReviewChecks.Run();

if (args.Length == 3 && args[2] == "--express-peer")
{
    ExpressCases.ExportGoldenCorpus(Path.GetFullPath(args[0]), args[1]);
    return 0;
}

if (args.Length is < 2 or > 3 || (args.Length == 3 && args[2] != "--scaling"))
{
    Console.Error.WriteLine("Usage: Conformance <pinned-assets> <results.json> [--scaling | --express-peer]");
    return 2;
}

var assets = Path.GetFullPath(args[0]);
var scaling = args.Length == 3;
using var baseline = JsonDocument.Parse(File.ReadAllText("upstream/a2ui-baseline.json"));
var revision = baseline.RootElement.GetProperty("revision").GetString();
var yaml = new DeserializerBuilder().WithAttemptingUnquotedStringTypeDeserialization()
    .WithNodeDeserializer(new DoubleScalarDeserializer(), syntax => syntax.OnTop()).Build();
var results = new List<CaseResult>();

if (!scaling)
{
    ExpressionChecks.Run();
    DirectJsonV091Checks.Run(assets);
}

foreach (var suite in new[] { "core", "agent" })
{
    var directory = Path.Combine(assets, "conformance", suite);
    foreach (var file in Directory.EnumerateFiles(directory, "*.yaml", SearchOption.AllDirectories).Order(StringComparer.Ordinal))
    {
        var path = Path.GetRelativePath(assets, file).Replace('\\', '/');
        var isScaling = Path.GetFileNameWithoutExtension(file).Contains("scaling", StringComparison.Ordinal);
        var source = File.ReadAllText(file);
        // The legacy suite contains an isolated surrogate in an expected partial result.
        // Keep it as a literal escape for inventory and exclude that legacy scenario.
        if (path == "conformance/agent/legacy/streaming_parser.yaml")
            source = source.Replace("text: \"Rocket \\ud83d\"", "text: \"Rocket \\\\ud83d\"", StringComparison.Ordinal);
        var document = ToJson(yaml.Deserialize<object>(source));
        var tests = document.ValueKind == JsonValueKind.Array ? document : document.TryGetProperty("tests", out var cases) ? cases : throw new InvalidDataException($"Unknown suite format in {path}.");
        foreach (var test in tests.EnumerateArray())
        {
            var id = ReadString(test, "name") ?? ReadString(test, "id")
                ?? throw new InvalidDataException($"Unnamed scenario in {path}.");
            var version = path == MacroCases.Path ? MacroCases.Version(test)
                : ReadString(test, "protocolVersion") ?? ReadString(test, "version")
                ?? ReadString(document, "protocolVersion") ?? ReadString(document, "version");
            var runScaling = scaling && path == "conformance/core/message_processor_scaling.yaml" &&
                id is "test_scaling_process_single_component_messages_relaxed_v10" or "test_scaling_process_single_component_messages_composition_v10";
            var agentScaling = scaling && (path == "conformance/agent/direct_json/scaling.yaml" &&
                !id.EndsWith("_v09", StringComparison.Ordinal) || path == "conformance/agent/express/scaling.yaml");
            if (isScaling != scaling)
            {
                results.Add(new(suite, path, id, version, GetProfile(path, version, test), "excluded", "Run mode excludes this case."));
                continue;
            }

            var profile = GetProfile(path, version, test);
            if (profile == "legacy-filed-1.0")
            {
                results.Add(new(suite, path, id, "1.0", profile, "pending",
                    "The upstream fixture uses a 1.0 envelope, though it is filed in the legacy inference suite."));
                continue;
            }
            if (profile == "0.9.1" && LegacyFixtureEvidence.Exclusion(path, id, test) is { } legacyExclusion)
            {
                results.Add(new(suite, path, id, version, profile, "excluded", legacyExclusion));
                continue;
            }
            var legacyNodes = NodeCases.HandlesLegacy(path, id);
            var legacyScaling = scaling && id == "test_scaling_stream_components_healed_v09";
            var legacyCommonType = path == CommonTypesV091Cases.Path && profile == "0.9.1";
            var legacyStandaloneFunction = path == "conformance/core/functions.yaml" && profile == "0.9.1" &&
                FunctionCases.IsStandaloneEvaluation(test);
            var legacyRendererCapabilities = path == "conformance/core/message_processor_v0_9.yaml" &&
                ReadString(test, "action") == "get_renderer_capabilities";
            var legacyWire = LegacyWireCases.Handles(path, id, profile);
            var legacyExpressPrompt = path == "conformance/agent/express/prompt_generator.yaml" && profile == "0.9.1";
            var legacyCatalog = LegacyCatalogCases.Handles(path, id);
            var legacySurface = LegacySurfaceCases.Handles(path, id);
            var legacyStream = LegacyStreamCases.Handles(path, id, profile);
            var legacyBuilder = path == BuilderCases.Path && profile == "0.9.1";
            var legacyAction = OutboundCases.HandlesLegacyAction(path, profile);
            var legacyExpression = FunctionCases.HandlesLegacyExpression(path, id);
            var legacyPromptOrLoad = DirectJsonV091Checks.HandlesPromptOrLoad(path, id);
            var legacyMacro = MacroCases.HandlesLegacy(path, id, profile);
            var legacyExpress = ExpressCases.HandlesLegacy(path, profile);
            var legacyFormat = AgentCases.HandlesLegacyFormat(path, profile);
            var legacyCase = legacyNodes || legacyScaling || legacyFormat || legacyExpress || legacyMacro || legacyPromptOrLoad || legacyExpression || legacyAction || legacyBuilder || legacyStream || legacySurface || legacyCatalog || legacyExpressPrompt || legacyWire || legacyRendererCapabilities || legacyCommonType || legacyStandaloneFunction || DirectJsonV091Checks.Handles(path, id);
            if (!legacyCase && !IsSharedPathCase(path, test) && ProfileCases.Classify(path, id) is { } classification)
            {
                var status = profile == "0.9.1" && classification.Status == "excluded" ? "pending" : classification.Status;
                results.Add(new(suite, path, id, version, profile, status, classification.Reason));
                continue;
            }

            const string Unclassified = "No conformance adapter or exclusion is registered for this case.";
            string? reason = (version, path) switch
            {
                _ when legacyCase => null,
                (_, MacroCases.Path) when MacroCases.IsLegacy(test) =>
                    "The case uses a v0.9 envelope. The suite defaults to v0.9 unless envelope_version names 1.0, and v0.9 is outside the profile.",
                ("v0.8" or "v0.9" or "v0.9.1" or "0.8" or "0.9" or "0.9.1", _) => "Legacy protocol is outside the profile.",
                (_, _) when path.StartsWith("conformance/agent/legacy/", StringComparison.Ordinal) => "Legacy protocol is outside the profile.",
                (_, "conformance/core/adapter_conformance.yaml") => "Renderer adapter is outside the headless profile.",
                _ when runScaling || agentScaling => null,
                (_, "conformance/core/message_processor_scaling.yaml") when id == "test_scaling_process_single_component_messages_v10" =>
                    "SurfaceSession requires topology validation and has no unchecked processing mode.",
                _ when CoreCases.CatalogExclusion(path, test, id) is { } catalogReason => catalogReason,
                _ when !scaling && CoreCases.Supports(path, id, test) => null,
                _ when !scaling && FunctionCases.Supports(path, test) => null,
                _ when OutboundCases.Handles(path) && OutboundCases.ExclusionReason(path, id) is { } outboundReason => outboundReason,
                _ when !scaling && OutboundCases.Handles(path) => null,
                _ when RpcCases.Handles(path) && RpcCases.ExclusionReason(path, id) is { } rpcReason => rpcReason,
                _ when !scaling && RpcCases.Handles(path) => null,
                (_, "conformance/core/functions.yaml" or "conformance/core/index_function.yaml")
                    when FunctionCases.ExclusionReason(path, test) is { } why => why,
                (_, "conformance/core/data_context.yaml") => null,
                _ when IsSharedPathCase(path, test) => null,
                (_, "conformance/core/accessibility.yaml") when id == "test_accessibility_v1_0_legacy_bare_accessibility_dual_read" =>
                    "The pinned 1.0 component schema requires @accessibility. Core does not accept the transitional bare spelling.",
                (_, "conformance/core/accessibility.yaml") when id == "test_accessibility_implicit_label_inference" =>
                    "Inferring accessible names from a platform's rendered controls belongs to renderer adapters.",
                (_, "conformance/core/accessibility.yaml") => null,
                (_, "conformance/core/node_resolution.yaml") when NodeCases.Supports(id) => null,
                (_, "conformance/core/node_resolution.yaml") => NodeCases.ExclusionReason(test, assets),
                (_, RendererFunctionCases.Path) when id == "test_call_renderer_function_checked_rejects_a_function_that_needs_user_activation" =>
                    "The fixture pairs requiresUserActivation with rendererOrAgent. The pinned catalog schema only allows this requirement on rendererOnly functions.",
                _ when !scaling && path == RendererFunctionCases.Path => null,
                (_, AgentFunctionCases.Path) when id is "test_handle_agent_function_without_catalog_id_runs_the_only_match"
                    or "test_handle_agent_function_without_catalog_id_and_no_match" =>
                    "The pinned 1.0 protocol requires the renderer to send the resolved catalogId. The fixtures expect dispatch or lookup without it.",
                _ when !scaling && path == AgentFunctionCases.Path => null,
                _ when !scaling && path == DataModelCases.Path => null,
                (_, MacroCases.Path) when id == "36_surface_lifecycle_delete_recreate_and_null_catalog_id" =>
                    "The case sends \"@catalogId\": null. The pinned message schema requires a string and Core rejects the null when it decodes the message, so the expander never sees it.",
                _ when !scaling && path == MacroCases.Path => null,
                (_, BuilderCases.Path) when id.EndsWith("_v1_0", StringComparison.Ordinal) => null,
                (_, BuilderCases.Path) => "Legacy protocol is outside the profile.",
                (_, ExpressStreamCases.Path or StreamedAnswerCases.Path or ExperimentalCases.AtomPath or ExperimentalCases.ElementalPath) => null,
                _ when suite == "agent" && ExpressCases.ExclusionReason(path, test) is { } expressReason => expressReason,
                _ when !scaling && suite == "agent" && ExpressCases.IsExpress(path, test) => null,
                _ when !scaling && AgentCases.Supports(path, test) => null,
                (_, "conformance/agent/direct_json/response_streaming.yaml") when test.GetProperty("args").GetRawText()
                    .Contains("catalog_v0_", StringComparison.Ordinal) => "Legacy protocol is outside the profile.",
                (_, "conformance/agent/catalog_transformer.yaml") when id == "test_function_pruning_on_catalog_without_functions" =>
                    "The source catalog fixture omits its ID. Registration requires a catalog identity before pruning.",
                (_, "conformance/core/validator_v1_0.yaml") when id == "test_v10_uax31_invalid_identifier_error" =>
                    "The fixture requires UAX #31 component IDs. The pinned common types schema defines ComponentId as a string.",
                (_, "conformance/core/message_processor_v1_0.yaml")
                    when id == "test_v10_get_renderer_data_model_filters_by_surface_protocol_version" =>
                    "The fixture creates a v0.9 surface alongside a 1.0 surface. Core supports only 1.0.",
                (_, "conformance/core/message_processor_v1_0.yaml")
                    when id == "test_v10_component_from_named_catalog_with_closed_schema_accepted" =>
                    "The fixture's additionalProperties: false rejects the common envelope fields under the pinned allOf composition.",
                (_, "conformance/core/message_processor_v1_0.yaml") when id is
                    "test_v10_component_catalog_override" or "test_v10_components_naming_catalogs_on_surface_without_default" or
                    "test_v10_update_components_mismatched_catalog_protocol_version_error" =>
                    "The fixture routes a component using bare catalogId. The pinned protocol uses @catalogId for component routing.",
                (_, "conformance/core/message_processor_v1_0.yaml")
                    when id == "test_v10_inline_catalog_id_and_metadata_standard_only_beside_inline_id" =>
                    "The fixture expects transitional schema mixin inference from bare metadata and catalogId.",
                (_, "conformance/core/reserved_keys.yaml") when id is
                    "test_escaped_doubled_at_unescaping" or "test_escaped_doubled_at_metadata_unescaping" =>
                    null,
                _ => Unclassified
            };
            if (reason is not null)
            {
                var status = reason == Unclassified ? "fail" : profile == "0.9.1" ? "pending" : "excluded";
                if (status == "pending" && reason == "Legacy protocol is outside the profile.")
                    reason = "The legacy fixture has no verified .NET adapter yet.";
                results.Add(new(suite, path, id, version, profile, status, reason));
            }
            else
            {
                try
                {
                    if (legacyNodes)
                        NodeCases.RunLegacy(test, assets);
                    else if (legacyScaling)
                        Console.WriteLine($"{id} {AgentScaling.RunLegacy(test, assets)}");
                    else if (legacyCommonType)
                        CommonTypesV091Cases.Run(test, assets);
                    else if (legacyFormat)
                        AgentCases.RunLegacyFormat(test);
                    else if (legacyExpress)
                        ExpressCases.RunLegacy(test, assets);
                    else if (legacyMacro)
                        MacroCases.RunLegacy(test, document, assets);
                    else if (legacyPromptOrLoad)
                        DirectJsonV091Checks.RunPromptOrLoad(test, assets);
                    else if (legacyExpression)
                        FunctionCases.RunLegacyExpression(test, assets);
                    else if (legacyAction)
                        OutboundCases.RunLegacyAction(test);
                    else if (legacyBuilder)
                        BuilderCases.Run(test, assets, legacy: true);
                    else if (legacyStream)
                        LegacyStreamCases.Run(test, assets);
                    else if (legacySurface)
                        LegacySurfaceCases.Run(test, assets);
                    else if (legacyCatalog)
                        LegacyCatalogCases.Run(test, assets);
                    else if (legacyExpressPrompt)
                        AgentCases.RunLegacyExpressPrompt(test, assets);
                    else if (legacyWire)
                        LegacyWireCases.Run(test, assets);
                    else if (legacyRendererCapabilities)
                        RendererCapabilitiesV091Cases.Run(test);
                    else if (legacyStandaloneFunction)
                        FunctionCases.Run(assets, test);
                    else if (path == DirectJsonV091Checks.ParserPath)
                        DirectJsonV091Checks.RunParserCase(test);
                    else if (legacyCase && path == DirectJsonV091Checks.InferencePath)
                        DirectJsonV091Checks.RunCatalogueCase(test);
                    else if (legacyCase && path == DirectJsonV091Checks.CapabilitiesPath)
                        DirectJsonV091Checks.RunCapabilitiesCase(test);
                    else if (legacyCase)
                        DirectJsonV091Checks.RunUpstreamSchemaCase(test);
                    else if (agentScaling)
                        Console.WriteLine($"{id} {AgentScaling.Run(test, assets)}");
                    else if (runScaling)
                        Console.WriteLine($"{id} {CoreScaling.Run(test, assets)}");
                    else if (path == RendererFunctionCases.Path)
                        RendererFunctionCases.Run(test);
                    else if (path == AgentFunctionCases.Path)
                        AgentFunctionCases.Run(test, assets);
                    else if (path == DataModelCases.Path)
                        DataModelCases.Run(test);
                    else if (path == MacroCases.Path)
                        MacroCases.Run(test, document, assets);
                    else if (path == BuilderCases.Path)
                        BuilderCases.Run(test, assets);
                    else if (path is ExperimentalCases.AtomPath or ExperimentalCases.ElementalPath)
                        ExperimentalCases.Run(test, assets);
                    else if (path == StreamedAnswerCases.Path)
                        StreamedAnswerCases.Run(test, assets);
                    else if (path == ExpressStreamCases.Path)
                        ExpressStreamCases.Run(test, assets);
                    else if (suite == "agent" && ExpressCases.IsExpress(path, test))
                        ExpressCases.Run(test, assets);
                    else if (suite == "agent")
                        AgentCases.Run(test, assets);
                    else if (OutboundCases.Handles(path))
                        OutboundCases.Run(path, test, assets);
                    else if (RpcCases.Handles(path))
                        RpcCases.Run(path, test);
                    else if (path == "conformance/core/data_context.yaml" || IsSharedPathCase(path, test))
                        NodeCases.RunScope(test);
                    else if (path == "conformance/core/accessibility.yaml")
                        NodeCases.RunAccessibility(test);
                    else if (path == "conformance/core/reserved_keys.yaml" && id is
                        "test_escaped_doubled_at_unescaping" or "test_escaped_doubled_at_metadata_unescaping")
                        NodeCases.RunEscaping(test, assets);
                    else if (path == "conformance/core/node_resolution.yaml")
                        NodeCases.Run(test, assets);
                    else if (FunctionCases.Supports(path, test))
                        FunctionCases.Run(assets, test);
                    else
                        CoreCases.Run(path, test, assets);
                    results.Add(new(suite, path, id, version, GetProfile(path, version, test, exercised: !legacyCase), "pass", null));
                }
                catch (Exception failure)
                {
                    results.Add(new(suite, path, id, version, GetProfile(path, version, test, exercised: !legacyCase), "fail", failure.Message));
                }
            }
        }
    }
}

foreach (var (file, skip, failure) in ExpressCases.RunGoldenCorpus(assets, run: !scaling))
    {
        var status = skip is not null ? "excluded" : failure is null ? "pass" : "fail";
        results.Add(new("agent", file, "test_express_specification_round_trip_" + Path.GetFileNameWithoutExtension(file), null,
            "1.0", status, skip ?? failure?.Message));
    }

File.WriteAllText(args[1], JsonSerializer.Serialize(new { inventoryVersion = 2, revision, scaling, results },
    new JsonSerializerOptions(JsonSerializerDefaults.Web) { WriteIndented = true }));
foreach (var group in results.GroupBy(result => (result.Suite, result.Status)))
    Console.WriteLine($"{group.Key.Suite} {group.Key.Status}: {group.Count()}");

return results.Any(result => result.Status == "fail") ? 1 : 0;

static string? ReadString(JsonElement value, string key) =>
    value.ValueKind == JsonValueKind.Object && value.TryGetProperty(key, out var property)
    && property.ValueKind == JsonValueKind.String ? property.GetString() : null;

static bool IsSharedPathCase(string path, JsonElement test) =>
    path == "conformance/core/message_processor_v0_9.yaml" && ReadString(test, "action") == "resolve_path";

static string GetProfile(string path, string? version, JsonElement test, bool exercised = false)
{
    if (path == DirectJsonV091Checks.InferencePath && ReadString(test, "name") is
        "test_agent_v1_0_direct_json_envelope_parsing" or "test_express_compile_basic_column_and_text" or
        "test_elemental_compile_html_template_and_actions" or "test_atom_compile_s_expressions_and_data_model")
        return "legacy-filed-1.0";

    if (path == "conformance/core/adapter_conformance.yaml" ||
        path == "conformance/core/accessibility.yaml" &&
        ReadString(test, "name") == "test_accessibility_implicit_label_inference")
        return "renderer";

    if (path.StartsWith("conformance/agent/atom/", StringComparison.Ordinal) ||
        path.StartsWith("conformance/agent/elemental/", StringComparison.Ordinal))
        return "experimental";

    // These fixtures exercise the public data model API without a wire envelope.
    if (path == DataModelCases.Path || IsSharedPathCase(path, test))
        return "shared";

    // The current adapters exercise the 1.0 SDK, including rejection of legacy inputs.
    if (exercised || version is "1.0" or "v1.0")
        return "1.0";

    if (path == "conformance/core/actions.yaml" && ReadString(test, "name") is
        "test_action_event_with_data_binding" or "test_action_event_with_relative_scope" or "test_action_direct_name_shorthand")
        return "0.9.1";

    var json = test.GetRawText();
    if (version is "v0.8" or "0.8" || json.Contains("v0.8", StringComparison.Ordinal) ||
        json.Contains("v0_8", StringComparison.Ordinal) || json.Contains("_v08", StringComparison.Ordinal))
        return "other";

    if (path.StartsWith("conformance/agent/legacy/", StringComparison.Ordinal) ||
        version is "v0.9" or "v0.9.1" or "0.9" or "0.9.1" ||
        json.Contains("v0.9", StringComparison.Ordinal) || json.Contains("v0_9", StringComparison.Ordinal) ||
        json.Contains("_v09", StringComparison.Ordinal) || json.Contains("before_v1_0", StringComparison.Ordinal) ||
        json.Contains("before_v1_", StringComparison.Ordinal))
        return "0.9.1";

    return "1.0";
}

static JsonElement ToJson(object? value) => JsonSerializer.SerializeToElement(Normalize(value), new JsonSerializerOptions { MaxDepth = 256, NumberHandling = System.Text.Json.Serialization.JsonNumberHandling.AllowNamedFloatingPointLiterals });

static object? Normalize(object? value) => value switch
{
    IDictionary<object, object> map => map.ToDictionary(
        entry => Convert.ToString(entry.Key, System.Globalization.CultureInfo.InvariantCulture)!, entry => Normalize(entry.Value)),
    IList<object> list => list.Select(Normalize).ToArray(),
    _ => value
};

sealed record CaseResult(string Suite, string File, string Id, string? Version, string Profile, string Status, string? Reason);
