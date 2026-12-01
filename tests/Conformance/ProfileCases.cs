internal static class ProfileCases
{
    private const string Legacy = "Legacy protocol is outside the profile.";
    private const string RequestProcessor = "conformance/agent/request_processor.yaml";
    private const string PromptGenerator = "conformance/agent/express/prompt_generator.yaml";

    internal static (string Status, string Reason)? Classify(string path, string id) => (path, id) switch
    {
        ("conformance/core/message_processor_v0_8.yaml", _) => ("excluded", Legacy),
        ("conformance/core/message_processor_v0_9.yaml", _) =>
            ("excluded", "The 0.9.1 Agent batch API does not implement a legacy Core surface processor."),
        ("conformance/core/validator_v0_9.yaml", _) =>
            ("excluded", "This legacy validator scenario requires renderer state, catalogue selection, or renderer diagnostic assertions outside the Agent batch API."),
        ("conformance/agent/renderer_capabilities.yaml", _) when id.StartsWith("v0.", StringComparison.Ordinal) ||
            id == "both keys present returns only v0.9 key for v0.9" => ("excluded", Legacy),
        (RequestProcessor, "test_direct_json_create_format_accepts_several_v0_9_catalogs" or
            "test_express_create_format_rejects_several_v0_9_catalogs") => ("excluded", Legacy),
        (PromptGenerator, "test_express_snippet_omits_event_user_message_before_v1_0" or
            "test_express_snippet_omits_system_functions_before_v1_0") => ("excluded", Legacy),
        ("conformance/agent/direct_json/scaling.yaml", _) when id.EndsWith("_v09", StringComparison.Ordinal) =>
            ("excluded", "The 0.9.1 Direct JSON API supports batch compilation only."),
        _ => null
    };
}
