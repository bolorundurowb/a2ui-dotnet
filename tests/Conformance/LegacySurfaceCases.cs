using System.Text;
using System.Text.Json;
using A2UI.Core;

internal static class LegacySurfaceCases
{
    internal static bool Handles(string path, string id) =>
        path == "conformance/core/message_processor_v0_9.yaml" && id is
            "test_create_surface_basic" or "test_create_surface_send_data_model_enabled" or
            "test_create_surface_duplicate_error" or "test_create_surface_unknown_catalog_error" or
            "test_delete_surface_basic" or "test_update_components_add_and_query" or
            "test_update_components_modify_existing_properties" or "test_update_components_recreate_on_type_change" or
            "test_update_components_unknown_surface_error" or "test_update_data_model_basic" or
            "test_update_data_model_unknown_surface_error" or "test_get_renderer_data_model_filtering" or
            "test_get_renderer_data_model_empty_when_no_surfaces_enabled" or "test_v09_create_surface_basic" or
            "test_update_data_model_isolated_per_surface";

    internal static void Run(JsonElement test, string assets)
    {
        var path = test.GetProperty("catalogPaths")[0].GetString()!;
        CoreCases.Require(LegacyCatalog.TryLoad(File.ReadAllBytes(Path.Combine(assets, path)), out var basic, out var load),
            $"Legacy catalogue failed to load: {load}");
        // The pinned Python harness registers the fixture aliases for the Basic Catalogue.
        var catalogues = new Dictionary<string, LegacyCatalog>(StringComparer.Ordinal)
        {
            [basic!.Definition.GetProperty("catalogId").GetString()!] = basic,
            ["test-catalog"] = basic,
            ["v09-cat"] = basic
        };
        var state = new LegacySurfaceState(catalogues, validateCatalogue: false);
        A2uiDiagnostic? diagnostic = null;
        JsonElement? rendererError = null;
        foreach (var message in test.GetProperty("messages").EnumerateArray())
            if ((diagnostic = state.Apply(Encoding.UTF8.GetBytes(message.GetRawText()), out rendererError)) is not null)
                break;

        if (test.TryGetProperty("expectError", out var expectedError))
        {
            CoreCases.Require(diagnostic is not null && expectedError.GetProperty("category").ValueEquals(diagnostic.Code) &&
                diagnostic.Message.Contains(expectedError.GetProperty("message").GetString()!, StringComparison.Ordinal),
                $"Unexpected state diagnostic: {diagnostic}");
            if (expectedError.TryGetProperty("rendererError", out var expectedRenderer))
                CoreCases.Require(rendererError.HasValue && CoreCases.Equal(rendererError.Value, expectedRenderer),
                    $"Unexpected renderer error: {rendererError}");
            return;
        }
        CoreCases.Require(diagnostic is null, $"Unexpected state diagnostic: {diagnostic}");

        var expected = test.GetProperty("expect");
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
                CoreCases.Require(snapshot!.Components.Count == components.GetArrayLength(), "The component count differs.");
                foreach (var component in components.EnumerateArray())
                    CoreCases.Require(snapshot.Components.TryGetValue(component.GetProperty("id").GetString()!, out var actual) &&
                        CoreCases.Equal(actual, component), "The stored component differs.");
            }
        }
    }
}
