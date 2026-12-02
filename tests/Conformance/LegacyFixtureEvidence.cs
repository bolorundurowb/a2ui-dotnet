using System.Text.Json;

internal static class LegacyFixtureEvidence
{
    internal static string? Exclusion(string path, string id, JsonElement test)
    {
        if (path == DirectJsonV091Checks.InferencePath && test.TryGetProperty("args", out var args) &&
            args.TryGetProperty("version", out var version) && version.ValueEquals("0.8"))
            return "The prompt fixture explicitly selects A2UI 0.8 in args.version.";
        if (path == "conformance/agent/legacy/streaming_parser.yaml")
        {
            if (id == "test_v1_0_streaming_create_surface_inline_components" &&
                test.GetProperty("catalog").GetProperty("protocolVersion").ValueEquals("1.0"))
                return "The catalogue and createSurface envelope target A2UI 1.0, with inline components and data.";
            if (id == "test_cut_unicode_multibyte_emoji_v09")
                return "The expected intermediate value contains an unpaired UTF-16 high surrogate (U+D83D). The newer pinned 0.9 fixture expects the preceding valid text.";
        }
        if (path == "conformance/core/message_processor_v1_0.yaml" &&
            id == "test_v10_update_components_mismatched_catalog_protocol_version_error" &&
            test.GetProperty("messages").EnumerateArray().All(message => message.GetProperty("version").ValueEquals("1.0")))
            return "Both wire messages target A2UI 1.0. The fixture also uses a bare component catalogId where the pinned 1.0 schema uses @catalogId.";
        if (path == "conformance/core/rpc_functions.yaml" && id == "test_rpc_call_renderer_function_protocol_version_mismatch" &&
            test.GetProperty("args").GetProperty("message").GetProperty("version").ValueEquals("1.0"))
            return "The callRendererFunction request and its expected response are A2UI 1.0. A2UI 0.9.1 has no RPC envelope.";
        return null;
    }
}
