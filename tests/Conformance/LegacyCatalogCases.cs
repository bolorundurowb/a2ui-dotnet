using System.Text.Json;
using A2UI.Core;

internal static class LegacyCatalogCases
{
    internal static bool Handles(string path, string id) => path == "conformance/core/catalog.yaml" && id is
        "test_v09_basic_catalog_round_trip" or "test_v091_basic_catalog_round_trip" or
        "test_v09_minimal_catalog_round_trip" or "test_mcp_catalog_round_trip" or
        "test_v09_published_basic_catalog_validates_function_calls" or "test_v09_published_basic_catalog_rejects_function_call_extra_key" or
        "test_v09_published_minimal_catalog_validates_function_calls" or "test_v09_published_minimal_catalog_rejects_function_call_extra_key" or
        "test_v091_published_basic_catalog_validates_function_calls" or "test_v091_published_basic_catalog_rejects_function_call_extra_key";

    internal static void Run(JsonElement test, string assets)
    {
        var bytes = File.ReadAllBytes(Path.Combine(assets, test.GetProperty("catalogPath").GetString()!));
        CoreCases.Require(LegacyCatalog.TryLoad(bytes, out var catalog, out var diagnostic), $"Legacy catalogue failed to load: {diagnostic}");
        if (test.GetProperty("action").ValueEquals("round_trip"))
        {
            using var source = JsonDocument.Parse(bytes);
            using var result = JsonDocument.Parse(catalog!.ToJson());
            CoreCases.Require(CoreCases.Equal(source.RootElement, result.RootElement), "Round trip changed the legacy catalogue.");
            return;
        }

        var expected = test.GetProperty("expect");
        foreach (var (field, valid) in new[] { ("validComponents", true), ("invalidComponents", false) })
            if (expected.TryGetProperty(field, out var examples))
                foreach (var component in examples.EnumerateArray())
                {
                    var problem = catalog!.ValidateComponent(component);
                    CoreCases.Require((problem is null) == valid,
                        $"Unexpected result for {component.GetRawText()}: {problem}");
                }
    }
}
