using System.Text;
using System.Text.Json;
using A2UI.Core;

internal static class LegacyWireCases
{
    internal static bool Handles(string path, string id, string profile) =>
        path == "conformance/core/agent_to_renderer.yaml" && profile == "0.9.1" ||
        path == "conformance/core/message_processor_v0_9.yaml" && id is
            "test_create_surface_without_catalog_id_error" or "test_v091_create_surface_without_catalog_id_error" or
            "test_message_multiple_conflicting_update_types_error" or "test_v09_rejects_v08_begin_rendering_action" or
            "test_v09_non_string_surface_id_error" or "test_update_components_missing_id_error";

    internal static void Run(JsonElement test, string assets)
    {
        if (test.TryGetProperty("expectFile", out var expectedFile))
        {
            using var expected = JsonDocument.Parse(File.ReadAllText(Path.Combine(assets, expectedFile.GetString()!)));
            var schema = ProtocolSchemas.GetLegacyAgentToRendererSchema(test.GetProperty("protocolVersion").GetString()!);
            CoreCases.Require(CoreCases.Equal(schema, expected.RootElement), "Legacy wire schema differs from the pinned specification.");
            return;
        }

        A2uiDiagnostic? diagnostic = null;
        foreach (var message in test.GetProperty("messages").EnumerateArray())
            if ((diagnostic = LegacyWire.ReadAgentMessage(Encoding.UTF8.GetBytes(message.GetRawText()), out _)) is not null)
                break;
        var error = test.GetProperty("expectError");
        CoreCases.Require(diagnostic is not null && error.GetProperty("category").ValueEquals(diagnostic.Code) &&
            diagnostic.Message.Contains(error.GetProperty("message").GetString()!, StringComparison.Ordinal),
            $"Unexpected legacy wire diagnostic: {diagnostic}");
    }
}
