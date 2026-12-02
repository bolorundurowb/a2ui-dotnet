using System.Text;
using System.Text.Json;
using A2UI.Core;

internal static class LegacySurfaceCases
{
    internal static bool Handles(string path, string id) =>
        path == "conformance/core/error_responses.yaml" && id == "test_error_response_create_surface_invalid_theme_property" ||
        path == "conformance/core/message_processor_v1_0.yaml" && id == "test_v091_version_string_compatibility" ||
        path == "conformance/core/message_processor_v0_9.yaml" && id is
            "test_create_surface_basic" or "test_create_surface_send_data_model_enabled" or
            "test_create_surface_duplicate_error" or "test_create_surface_unknown_catalog_error" or
            "test_delete_surface_basic" or "test_update_components_add_and_query" or
            "test_update_components_modify_existing_properties" or "test_update_components_recreate_on_type_change" or
            "test_update_components_unknown_surface_error" or "test_update_data_model_basic" or
            "test_update_data_model_unknown_surface_error" or "test_get_renderer_data_model_filtering" or
            "test_get_renderer_data_model_empty_when_no_surfaces_enabled" or "test_v09_create_surface_basic" or
            "test_update_data_model_isolated_per_surface" or
            "test_update_components_create_without_type_error" or "test_topology_missing_root_error" or
            "test_topology_direct_circular_reference_error" or "test_topology_indirect_circular_reference_error" or
            "test_topology_self_reference_error" or "test_topology_dangling_child_reference_error" or
            "test_topology_orphaned_component_error" or "test_topology_structured_array_child_ref_ignores_sibling_strings" or
            "test_update_components_strict_schema_validation_failure" or "test_update_components_atomic_validation_rollback" or
            "test_create_surface_strict_theme_validation_failure" or "test_process_messages_wrapper_object" or
            "test_update_components_target_named_surface_only" or "test_v091_version_string_compatibility" or
            "test_v09_update_components_keeps_metadata_and_catalog_id_properties" or
            "test_v09_rejects_at_prefixed_component_envelope_keys" or "test_v09_metadata_is_an_ordinary_property" or
            "test_v09_metadata_with_extensions_stays_a_property" or "test_v09_update_components_keeps_bound_metadata_property" ||
        path == "conformance/core/validator_v0_9.yaml" && id is
            "test_v09_topology_circular_reference_error" or "test_v09_topology_dangling_child_reference_error" or
            "test_v09_topology_self_reference_error" or "test_v09_topology_orphaned_component_error" or
            "test_v09_topology_missing_root_component_error" or "test_v09_topology_template_child_reachable" or
            "test_v09_multi_surface_independent_roots" or "test_custom_catalog_0_9" or
            "test_recursion_limit_function_call_depth_exceeded_error" or
            "test_v09_unknown_component_type" or
            "test_v09_unknown_component_property" or
            "test_v09_unknown_nested_function" or
            "test_v09_multiple_component_validation_errors" or
            "test_v09_topology_duplicate_component_id_error" or
            "test_v09_topology_template_dangling_reference_error" or
            "test_v09_invalid_binding_path_error" or
            "test_v09_component_nesting_depth_limit_exceeded_error" or
            "test_v09_component_nesting_depth_within_limit" or
            "test_v09_data_model_nesting_depth_limit_exceeded_error" or
            "test_v09_multi_surface_missing_root_error" or
            "test_v09_incremental_update_without_root" or
            "test_v09_incremental_update_self_reference_error" or
            "test_v09_incremental_update_circular_reference_error" or
            "test_v09_incremental_update_duplicate_component_id_error" or
            "test_v09_topology_structured_array_item_dangling_child_error" or
            "test_v09_topology_plain_string_property_not_treated_as_child_ref" or
            "test_v09_topology_component_id_array_dangling_reference_error" or
            "test_v09_topology_component_id_array_child_reachable" or
            "test_v09_topology_component_id_array_partial_dangling_reference_error" or
            "test_v09_topology_component_id_array_circular_reference_error" or
            "test_v09_theme_schema_validation_error" or
            "test_v09_incremental_update_same_component_id_across_messages" or
            "test_validator_theme_schema" or
            "test_v09_allowed_callers_does_not_restrict_bindings";

    internal static void Run(JsonElement test, string assets)
    {
        var catalogues = new Dictionary<string, LegacyCatalog>(StringComparer.Ordinal)
        {
            ["basic"] = LegacyCatalog.BasicV09
        };
        if (test.TryGetProperty("catalogPaths", out var paths))
            foreach (var path in paths.EnumerateArray())
            {
                var basic = Register(File.ReadAllBytes(Path.Combine(assets, path.GetString()!)), catalogues);
                // The pinned harness registers these fixture aliases for the Basic Catalogue.
                catalogues.TryAdd("test-catalog", basic);
                catalogues.TryAdd("v09-cat", basic);
                catalogues.TryAdd("https://a2ui.org/basic-catalog", basic);
            }
        if (test.TryGetProperty("catalogs", out var inline))
            foreach (var catalogue in inline.EnumerateArray())
                Register(Encoding.UTF8.GetBytes(catalogue.GetRawText()), catalogues);

        if (test.TryGetProperty("catalog", out var single))
            Register(Encoding.UTF8.GetBytes(single.GetRawText()), catalogues);

        var strict = test.TryGetProperty("strictMode", out var mode)
            ? mode.GetBoolean() : test.GetProperty("action").ValueEquals("validate");
        var state = new LegacySurfaceState(catalogues, validateCatalogue: strict, validateGraph: strict);
        if (test.TryGetProperty("steps", out var steps))
            foreach (var step in steps.EnumerateArray())
                RunStep(state, step, test);
        else
            RunStep(state, test, test);
    }

    private static LegacyCatalog Register(byte[] bytes, Dictionary<string, LegacyCatalog> catalogues)
    {
        CoreCases.Require(LegacyCatalog.TryLoad(bytes, out var catalog, out var load), $"Legacy catalogue failed to load: {load}");
        catalogues.Add(catalog!.Definition.GetProperty("catalogId").GetString()!, catalog);
        return catalog;
    }

    private static void RunStep(LegacySurfaceState state, JsonElement step, JsonElement test)
    {
        A2uiDiagnostic? diagnostic = null;
        JsonElement? rendererError = null;
        A2uiDiagnostic? validationDetail = null;
        var messages = step.TryGetProperty("messages", out var declaredMessages) ? declaredMessages : step.GetProperty("payload");
        if (messages.ValueKind == JsonValueKind.Object)
            messages = messages.GetProperty("messages");
        foreach (var message in messages.EnumerateArray())
        {
            if (message.TryGetProperty("updateComponents", out var update))
            {
                var id = update.GetProperty("surfaceId").GetString()!;
                state.TryGetSurface(id, out var prior, out _);
                diagnostic = state.Apply(Encoding.UTF8.GetBytes(message.GetRawText()), out rendererError, out validationDetail);
                if (diagnostic is not null)
                {
                    state.TryGetSurface(id, out var after, out _);
                    CoreCases.Require(ReferenceEquals(prior, after), "A rejected component update changed the committed snapshot.");
                    break;
                }
            }
            else if ((diagnostic = state.Apply(Encoding.UTF8.GetBytes(message.GetRawText()), out rendererError)) is not null)
                break;
        }

        if (step.TryGetProperty("expectError", out var expectedError))
        {
            if (expectedError.ValueKind == JsonValueKind.String)
            {
                CoreCases.Require(diagnostic?.Message.Contains(expectedError.GetString()!, StringComparison.Ordinal) == true,
                    $"Unexpected state diagnostic: {diagnostic}");
                return;
            }
            CoreCases.Require(diagnostic is not null && expectedError.GetProperty("category").ValueEquals(diagnostic.Code) &&
                (!expectedError.TryGetProperty("message", out var message) ||
                 diagnostic.Message.Contains(message.GetString()!, StringComparison.Ordinal)), $"Unexpected state diagnostic: {diagnostic}");
            if (expectedError.TryGetProperty("details", out var details))
            {
                CoreCases.Require(details.GetArrayLength() == 1 && validationDetail is not null, "Expected one component schema detail.");
                var detail = details[0];
                var code = validationDetail!.Code == "missingProperty" ? "missing_field" : "invalid_value";
                CoreCases.Require(detail.GetProperty("path").ValueEquals(validationDetail.Path) && detail.GetProperty("code").ValueEquals(code),
                    $"Unexpected component schema detail: {validationDetail}.");
            }
            if (expectedError.TryGetProperty("path", out var expectedPath))
                CoreCases.Require(expectedPath.ValueEquals(diagnostic!.Path), $"Unexpected diagnostic path: {diagnostic.Path}");
            if (expectedError.TryGetProperty("rendererError", out var expectedRenderer))
                CoreCases.Require(rendererError.HasValue && Matches(rendererError.Value, expectedRenderer, allowMessageFragment: true),
                    $"Unexpected renderer error: {rendererError}");
            return;
        }
        CoreCases.Require(diagnostic is null, $"Unexpected state diagnostic: {diagnostic}");

        if (!step.TryGetProperty("expect", out var expected))
            return;
        if (test.GetProperty("action").ValueEquals("get_renderer_data_model"))
        {
            var actual = state.GetRendererDataModel(test.GetProperty("args").GetProperty("version").GetString()!);
            CoreCases.Require(actual is null ? expected.ValueKind == JsonValueKind.Null : CoreCases.Equal(actual.Value, expected),
                $"Unexpected data-model metadata: {actual}");
            return;
        }

        foreach (var surface in expected.GetProperty("surfaces").EnumerateObject())
        {
            var exists = state.TryGetSurface(surface.Name, out var snapshot, out var theme);
            var definition = surface.Value;
            CoreCases.Require(exists == (!definition.TryGetProperty("exists", out var presence) || presence.GetBoolean()),
                $"Unexpected surface presence for '{surface.Name}'.");
            if (!exists)
                continue;
            if (definition.TryGetProperty("theme", out var expectedTheme))
                CoreCases.Require(CoreCases.Equal(theme, expectedTheme), "The surface theme differs.");
            if (definition.TryGetProperty("sendDataModel", out var send))
                CoreCases.Require(snapshot!.SendDataModel == send.GetBoolean(), "The sendDataModel flag differs.");
            if (definition.TryGetProperty("dataModel", out var data))
                CoreCases.Require(CoreCases.Equal(snapshot!.DataModel, data), "The data model differs.");
            if (definition.TryGetProperty("components", out var components))
            {
                var resolveBindings = test.GetProperty("name").ValueEquals("test_v09_update_components_keeps_bound_metadata_property");
                if (components.ValueKind == JsonValueKind.Array)
                {
                    CoreCases.Require(snapshot!.Components.Count == components.GetArrayLength(), "The component count differs.");
                    foreach (var component in components.EnumerateArray())
                        CheckComponent(component.GetProperty("id").GetString()!, component, snapshot, resolveBindings);
                }
                else
                    foreach (var component in components.EnumerateObject())
                        CheckComponent(component.Name, component.Value, snapshot!, resolveBindings);
            }
        }
    }

    private static void CheckComponent(string id, JsonElement expected, SurfaceSnapshot snapshot, bool resolveBindings)
    {
        CoreCases.Require(snapshot.Components.TryGetValue(id, out var actual), $"Component '{id}' is missing.");
        if (resolveBindings)
        {
            var diagnostic = LegacyExpressions.ResolveBindings(snapshot, "/", actual, out var resolved);
            CoreCases.Require(diagnostic is null, $"Component '{id}' binding failed: {diagnostic}");
            actual = resolved;
        }
        CoreCases.Require(Matches(actual, expected), $"Component '{id}' differs.");
    }

    private static bool Matches(JsonElement actual, JsonElement expected, bool allowMessageFragment = false) =>
        expected.ValueKind == JsonValueKind.Object
            ? actual.ValueKind == JsonValueKind.Object && expected.EnumerateObject().All(member =>
                actual.TryGetProperty(member.Name, out var value) &&
                (allowMessageFragment && member.NameEquals("message")
                    ? value.ValueKind == JsonValueKind.String && value.GetString()!.Contains(member.Value.GetString()!, StringComparison.Ordinal)
                    : Matches(value, member.Value, allowMessageFragment)))
            : CoreCases.Equal(actual, expected);
}
