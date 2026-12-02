using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using A2UI.Agent;
using A2UI.Core;

internal static class DirectJsonV091Checks
{
    // Only the schema-only scenarios whose assertions can run through the
    // Agent batch compiler. The other validator cases need renderer state,
    // custom catalogues, or renderer diagnostic translation.
    internal const string InferencePath = "conformance/agent/legacy/inference_format.yaml";
    internal const string CapabilitiesPath = "conformance/agent/renderer_capabilities.yaml";
    internal const string ParserPath = "conformance/agent/legacy/parser.yaml";

    internal static bool Handles(string path, string id) =>
        path == ParserPath ||
        path == InferencePath && id.StartsWith("test_select_catalog_", StringComparison.Ordinal) ||
        path == CapabilitiesPath && id.StartsWith("v0.9", StringComparison.Ordinal) ||
        path == CapabilitiesPath && id == "both keys present returns only v0.9 key for v0.9" ||
        path == "conformance/core/validator_v0_9.yaml" && id is
            "test_v09_child_list_template_missing_path_error" or
            "test_v09_function_argument_schema_mismatch_error" or
            "test_v09_update_data_model_invalid_path_error";

    internal static bool HandlesPromptOrLoad(string path, string id) => path == InferencePath && id is
        "test_generate_system_prompt_with_schema" or "test_generate_system_prompt_v0_9_common_types" or
        "test_manager_keeps_strict_validation" or "test_schema_manager_init_custom_catalog";

    internal static void RunPromptOrLoad(JsonElement test, string assets)
    {
        if (test.GetProperty("action").ValueEquals("generate_prompt"))
        {
            var args = test.GetProperty("args");
            var application = DirectJsonPrompt.CreateV091(LegacyCatalog.BasicV09, args.GetProperty("roleDescription").GetString()!,
                args.GetProperty("includeSchema").GetBoolean(), version: "v" + args.GetProperty("version").GetString());
            foreach (var part in test.GetProperty("expectContains").EnumerateArray())
                Require(application.Text.Contains(part.GetString()!, StringComparison.Ordinal), $"Expected prompt text {part}.");
            return;
        }

        var definitions = new List<JsonElement>();
        foreach (var config in test.GetProperty("catalogConfigs").EnumerateArray())
        {
            var path = Path.Combine(assets, "conformance", config.GetProperty("path").GetString()!);
            Require(LegacyCatalog.TryLoad(File.ReadAllBytes(path), out var catalog, out var error), $"Catalogue load failed: {error}");
            definitions.Add(catalog!.Definition);
        }
        var expected = test.GetProperty("expect");
        if (expected.TryGetProperty("supportedCatalogIds", out var ids))
        {
            var error = RendererCapabilitiesV091.Create(definitions, false, out var capabilities);
            Require(error is null && CoreCases.Equal(ids, capabilities.GetProperty("v0.9").GetProperty("supportedCatalogIds")),
                $"Catalogue IDs differ: {error}");
        }
        else
            foreach (var entry in expected.EnumerateObject())
                Require(CoreCases.Equal(entry.Value, definitions[0].GetProperty(entry.Name)), $"Catalogue field '{entry.Name}' differs.");
    }

    internal static void RunCatalogueCase(JsonElement test)
    {
        var args = test.GetProperty("args");
        var registered = args.GetProperty("supportedCatalogs").EnumerateArray().ToArray();
        var allowInline = args.TryGetProperty("acceptsInlineCatalogs", out var flag) && flag.GetBoolean();
        var success = CatalogNegotiation.TrySelectV091Catalog(registered, args.GetProperty("clientCapabilities"),
            allowInline, out var selected, out var diagnostic);

        if (test.TryGetProperty("expectError", out var expectedError))
        {
            Require(!success && diagnostic is not null && diagnostic.Code == expectedError.GetProperty("category").GetString() &&
                diagnostic.Message.Contains(expectedError.GetProperty("message").GetString()!, StringComparison.Ordinal),
                $"Unexpected legacy catalogue diagnostic: {diagnostic}.");
            return;
        }
        Require(success, $"Legacy catalogue selection failed: {diagnostic}.");
        if (test.TryGetProperty("expectSelected", out var id))
            Require(selected.GetProperty("catalogId").ValueEquals(id.GetString()), "Unexpected selected catalogue ID.");
        else
            Require(JsonNode.DeepEquals(JsonNode.Parse(selected.GetRawText()), JsonNode.Parse(test.GetProperty("expect").GetRawText())),
                $"Unexpected merged catalogue: {selected}.");
    }

    internal static void RunCapabilitiesCase(JsonElement test)
    {
        var metadata = test.GetProperty("args").GetProperty("metadata");
        var success = CatalogNegotiation.TryReadV091Capabilities(metadata, out var capabilities, out var diagnostic);
        if (test.TryGetProperty("expect_error", out var error))
        {
            Require(!success && diagnostic?.Code == error.GetProperty("category").GetString(),
                $"Unexpected legacy capabilities diagnostic: {diagnostic}.");
            return;
        }

        var expected = test.GetProperty("expect");
        Require(success && (expected.ValueKind == JsonValueKind.Null
            ? capabilities.ValueKind == JsonValueKind.Undefined
            : capabilities.ValueKind != JsonValueKind.Undefined &&
                JsonNode.DeepEquals(JsonNode.Parse(expected.GetRawText()), JsonNode.Parse(capabilities.GetRawText()))),
            $"Unexpected legacy capabilities: {diagnostic}.");
    }

    internal static void RunParserCase(JsonElement test)
    {
        var input = test.GetProperty("input").GetString()!;
        var action = test.GetProperty("action").GetString();
        if (action == "has_parts")
        {
            Require(DirectJson.Unwrap(input).Any(part => part.IsPayload && part.IsFinal) ==
                test.GetProperty("expect").GetBoolean(), "Unexpected legacy response framing.");
            return;
        }

        A2UI.Core.A2uiDiagnostic? diagnostic;
        JsonNode? actual = null;
        if (action == "fix_payload")
        {
            diagnostic = DirectJson.ParseV091Payload(input, out var payload);
            if (diagnostic is null)
                actual = JsonNode.Parse(payload.GetRawText());
        }
        else if (action == "parse_full")
        {
            diagnostic = DirectJson.ParseV091Response(input, out var parts);
            if (diagnostic is null)
            {
                var entries = new JsonArray();
                foreach (var part in parts)
                {
                    var entry = new JsonObject { ["text"] = part.Text };
                    if (part.Payload is { } payload)
                        entry["a2ui"] = JsonNode.Parse(payload.GetRawText());
                    entries.Add(entry);
                }
                actual = entries;
            }
        }
        else
            throw new InvalidDataException($"Unknown legacy parser action {action}.");

        if (test.TryGetProperty("expectError", out var expectedError))
            Require(diagnostic is not null && diagnostic.Code == expectedError.GetProperty("category").GetString() &&
                diagnostic.Message.Contains(expectedError.GetProperty("message").GetString()!, StringComparison.Ordinal),
                $"Unexpected legacy parser diagnostic: {diagnostic}.");
        else
            Require(diagnostic is null && JsonNode.DeepEquals(actual, JsonNode.Parse(test.GetProperty("expect").GetRawText())),
                $"Unexpected legacy parser result: {diagnostic ?? (object?)actual}.");
    }

    internal static void RunUpstreamSchemaCase(JsonElement test)
    {
        foreach (var step in test.GetProperty("steps").EnumerateArray())
        {
            var error = DirectJson.CompileV091(step.GetProperty("messages").GetRawText(), out var messages);
            if (!step.TryGetProperty("expectError", out var expected))
            {
                Require(error is null, $"The legacy batch was rejected: {error}");
                continue;
            }

            Require(error is { Code: not "ParseError" } && messages.Count == 0 &&
                expected.GetProperty("category").ValueEquals("ValidationError"),
                $"Expected a legacy schema validation error, received {error}.");
            if (expected.TryGetProperty("message", out var message))
                Require(error!.Message.Contains(message.GetString()!, StringComparison.Ordinal),
                    $"The legacy validation message differs: {error}.");
        }
    }

    internal static void Run(string assets)
    {
        var examples = Path.Combine(assets, "specification/v0_9_1/catalogs/basic/examples");
        foreach (var example in Directory.EnumerateFiles(examples, "*.json").Order(StringComparer.Ordinal))
        {
            using var input = JsonDocument.Parse(File.ReadAllText(example));
            var entries = input.RootElement.GetProperty("messages");
            var error = DirectJson.CompileV091(entries.GetRawText(), out var compiled);
            Require(error is null && compiled.Count == entries.GetArrayLength(),
                $"The pinned 0.9.1 example {Path.GetFileName(example)} was rejected: {error}");
        }

        var path = Path.Combine(examples, "scaffold-simple-text.json");
        using var fixture = JsonDocument.Parse(File.ReadAllText(path));
        var batch = fixture.RootElement.GetProperty("messages");
        foreach (var version in new[] { "v0.9", "v0.9.1" })
        {
            var raw = batch.GetRawText().Replace("\"v0.9\"", $"\"{version}\"", StringComparison.Ordinal);
            var error = DirectJson.CompileV091(raw, out var messages);
            Require(error is null, $"The pinned 0.9.1 example was rejected: {error}");
            Require(messages.Count == 2 && messages[1].GetProperty("version").GetString() == version &&
                messages[1].GetProperty("updateComponents").GetProperty("components")[0].GetProperty("id").GetString() == "root",
                "The renderer batch must retain operation order and wire version.");
        }

        var invalid = batch.GetRawText().Replace("\"Text\"", "\"UnknownComponent\"", StringComparison.Ordinal);
        Require(DirectJson.CompileV091(invalid, out var rejected) is not null && rejected.Count == 0,
            "An unknown component must reject the whole batch.");
        Require(DirectJson.CompileV091("""{"version":"v0.9.1","createSurface":{"surfaceId":"test"}}""", out _) is not null,
            "Legacy surface creation must declare its catalogue.");
        Require(DirectJson.CompileV091("""{"version":"v0.9.1","createSurface":{"surfaceId":"test","catalogId":"unknown"}}""", out _) is not null,
            "The Basic Catalogue compiler must reject an unsupported catalogue.");
        Require(DirectJson.CompileV091("""{"version":"1.0","deleteSurface":{"surfaceId":"test"}}""", out _) is not null,
            "The explicit legacy compiler must reject a 1.0 envelope.");

        var action = """
            {"version":"v0.9.1","action":{"name":"submit","surfaceId":"test","sourceComponentId":"root",
            "timestamp":"2026-12-01T09:00:00Z","context":{"name":"Ada"}}}
            """;
        var buffer = Encoding.UTF8.GetBytes(action);
        Require(DirectJson.ParseV091RendererMessage(buffer, out var parsed) is null,
            "A renderer action must be accepted.");
        buffer.AsSpan().Clear();
        Require(parsed.GetProperty("action").GetProperty("context").GetProperty("name").GetString() == "Ada",
            "The parsed renderer action must own its input.");
        Require(DirectJson.ParseV091RendererMessage(Encoding.UTF8.GetBytes(action.Replace("\"context\"", "\"other\"", StringComparison.Ordinal)), out _) is not null,
            "A renderer action must contain context.");

        Require(DirectJson.ParseV091RendererMessage(
            """{"version":"v0.9","error":{"code":"VALIDATION_FAILED","surfaceId":"test","path":"/text","message":"Expected text."}}"""u8.ToArray(),
            out var rendererError) is null && rendererError.GetProperty("error").GetProperty("path").ValueEquals("/text"),
            "A renderer validation error must preserve its path.");
        Require(DirectJson.ParseV091RendererMessage(
            """{"version":"v0.9.1","error":{"code":"VALIDATION_FAILED","surfaceId":"test","message":"Expected text."}}"""u8.ToArray(),
            out _) is not null, "A renderer validation error must include its path.");
    }

    private static void Require(bool condition, string message)
    {
        if (!condition)
            throw new InvalidDataException(message);
    }
}
