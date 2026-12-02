using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using A2UI.Agent;
using A2UI.Core;

internal static class LegacyStreamCases
{
    private static bool UsesLegacyProjection(string id) => id is
        "test_waiting_for_root_component_v09" or "test_complete_surface_ignore_orphan_component_v09" or
        "test_partial_single_child_string_v09" or "test_partial_template_componentId_v09" or
        "test_partial_children_lists_v09" or "test_no_placeholders_without_placeholder_component_v09" or
        "test_multiple_re_yielding_scenarios_v09" or "test_sniff_partial_component_discards_empty_children_dict_v09" or
        "test_partial_empty_dict_discarded_v09" or "test_multiple_concurrent_surfaces_v09" or "test_incremental_yielding_v09";

    internal static bool Handles(string path, string id, string profile) =>
        profile == "0.9.1" && (path == "conformance/agent/direct_json/response_streaming.yaml" ||
            path == "conformance/agent/legacy/streaming_parser.yaml" && (UsesLegacyProjection(id) || id is
                "test_only_create_surface_v09" or
                "test_partial_json_and_incremental_yielding_v09" or
                "test_data_model_after_components_v09" or
                "test_cut_atomic_id_v09" or
                "test_cut_cuttable_text_v09" or
                "test_incremental_data_model_streaming_v09" or
                "test_sniff_partial_component_enforces_required_fields_v09" or
                "test_v09_path_heuristic_relative_path" or
                "test_interleaved_conversational_text_v09" or "test_split_tag_handling_for_text_v09" or
                "test_multiple_a2ui_blocks_v09" or "test_circular_reference_detection_v09" or
                "test_self_reference_detection_v09" or "test_create_surface_missing_catalog_id_v09" or
                "test_strict_begin_rendering_validation_v09" or "test_yield_validation_failure_v09" or
                "test_custom_cuttable_keys" or "test_partial_paths_v09" or "test_cut_path_v09" or
                "test_cut_number_literals_v09" or "test_cut_escape_sequences_v09" or "test_delete_surface_buffering_v09" or
                "test_data_model_before_components_v09" or "test_message_ordering_buffering_v09" or
                "test_sniff_partial_invalid_datamodel_fails_gracefully_v09" or "test_sniff_partial_datamodel_with_cut_key_v09" or
                "test_sniff_partial_datamodel_cumulative_unmodified_keys_v09" or
                "test_sniff_partial_datamodel_prunes_empty_keys_v09" or "test_sniff_partial_datamodel_prunes_empty_trailing_dict_v09" or
                "test_delta_streaming_correctness_v09"));

    internal static void Run(JsonElement test, string assets)
    {
        var modern = test.TryGetProperty("args", out var args);
        var bytes = modern
            ? File.ReadAllBytes(Path.Combine(assets, "conformance", args.GetProperty("catalog").GetString()!))
            : Encoding.UTF8.GetBytes(test.GetProperty("catalog").GetProperty("catalogSchema").GetRawText());
        CoreCases.Require(LegacyCatalog.TryLoad(bytes, out var catalog, out var load), $"Could not load the stream catalogue: {load}");
        var definitions = new Dictionary<string, LegacyCatalog>(StringComparer.Ordinal)
        {
            [catalog!.Definition.GetProperty("catalogId").GetString()!] = catalog
        };
        var keys = modern
            ? args.TryGetProperty("progressive_keys", out var keyList) ? ReadKeys(keyList) : []
            : test.GetProperty("catalog").TryGetProperty("customCuttableKeys", out var custom)
                ? ReadKeys(custom) : ["text", "title", "description", "label"];
        static string[] ReadKeys(JsonElement list) => list.EnumerateArray().Select(key => key.GetString()!).ToArray();
        var wrapped = !modern || !args.TryGetProperty("wrapped", out var flag) || flag.GetBoolean();
        var preserveText = test.GetProperty("name").GetString() is "test_interleaved_conversational_text_v09" or
            "test_split_tag_handling_for_text_v09" or "test_multiple_a2ui_blocks_v09";
        var validate = !test.TryGetProperty("disableValidation", out var setting) || !setting.GetBoolean();
        LegacyDirectJsonStream Create() => new(new LegacySurfaceState(definitions, validateCatalogue: validate), keys, wrapped,
            modern && args.TryGetProperty("after_rejected_block", out _)) {
                PreserveTextWhitespace = preserveText,
                ReportCompleteMessageErrors = !modern,
                RepairMalformedBlocks = !modern,
                IgnoreUnknownSurfaceDeletes = !modern,
                AllowEarlySurfaceUpdates = !modern,
                PreviewCompleteDataFields = !modern,
                InheritMissingEnvelopeVersion = !modern,
                ProjectReachableComponents = UsesLegacyProjection(test.GetProperty("name").GetString()!)
            };

        var stream = Create();
        var yielded = new List<LegacyStreamPart>();
        var input = new StringBuilder();
        var n = 0;
        foreach (var step in test.GetProperty("steps").EnumerateArray())
        {
            n++;
            var chunk = step.GetProperty("input").GetString()!;
            input.Append(chunk);
            var error = stream.Read(chunk, out var parts);
            if (step.TryGetProperty("expect_in_block", out var block))
                CoreCases.Require(stream.InBlock == block.GetBoolean(), $"Step {n}: block state differs.");
            if (step.TryGetProperty("expectError", out var oldError))
            {
                CoreCases.Require(error?.Message.Contains(oldError.GetString()!, StringComparison.Ordinal) == true,
                    $"Step {n}: unexpected legacy diagnostic {error}.");
                return;
            }
            if (step.TryGetProperty("expect_error", out var expectedError))
            {
                CompareError(error, expectedError, n);
                if (step.TryGetProperty("expect_partial_results", out var prefix))
                    Compare(parts, prefix, n);
                return;
            }
            CoreCases.Require(error is null, $"Step {n}: {error}");
            Compare(parts, step.GetProperty("expect"), n);
            yielded.AddRange(parts);
        }
        // The older process_chunk fixture exercises Feed only and omits the closing payload delimiter.
        if (!modern)
            return;
        var final = stream.Read("", out var last, final: true);
        if (test.TryGetProperty("expect_error", out var closeError))
        {
            CompareError(final, closeError, n + 1);
            return;
        }
        CoreCases.Require(final is null, $"Closing legacy stream: {final}");
        if (test.TryGetProperty("expect_close", out var close))
            Compare(last, close, n + 1);
        yielded.AddRange(last);
        if (test.TryGetProperty("expect_matches_single_shot", out var match) && match.GetBoolean())
        {
            var single = Create();
            var error = single.Read(input.ToString(), out var all, final: true);
            CoreCases.Require(error is null && JsonNode.DeepEquals(Normalise(yielded), Normalise(all)),
                $"Single-shot and streamed parts differ: {error}");
        }
    }

    private static void CompareError(A2uiDiagnostic? actual, JsonElement expected, int step) =>
        CoreCases.Require(actual is not null && expected.GetProperty("category").ValueEquals(actual.Code) &&
            (!expected.TryGetProperty("message", out var message) || actual.Message.Contains(message.GetString()!, StringComparison.Ordinal)),
            $"Step {step}: unexpected stream diagnostic {actual}.");

    private static void Compare(IReadOnlyList<LegacyStreamPart> parts, JsonElement expected, int step)
    {
        var actual = new JsonArray(parts.Select(Part).ToArray());
        CoreCases.Require(JsonNode.DeepEquals(actual, JsonNode.Parse(expected.GetRawText())),
            $"Step {step}: got {actual.ToJsonString()}.");
    }

    private static JsonArray Normalise(IEnumerable<LegacyStreamPart> parts)
    {
        var result = new JsonArray();
        var text = new StringBuilder();
        foreach (var part in parts)
        {
            if (part.Text is not null)
            {
                text.Append(part.Text);
                continue;
            }
            if (text.Length > 0)
                result.Add((JsonNode)Part(new(Text: text.ToString())));
            text.Clear();
            result.Add((JsonNode)Part(part));
        }
        if (text.Length > 0)
            result.Add((JsonNode)Part(new(Text: text.ToString())));
        return result;
    }

    private static JsonObject Part(LegacyStreamPart part)
    {
        var result = new JsonObject();
        if (part.Text is not null)
            result["text"] = part.Text;
        if (part.Messages is not null)
            result["a2ui"] = new JsonArray(part.Messages.Select(message => JsonNode.Parse(message.GetRawText())).ToArray());
        if (part.Error is not null)
            result["error"] = new JsonObject { ["category"] = part.Error.Code };
        return result;
    }
}
