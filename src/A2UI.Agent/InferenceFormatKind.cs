namespace A2UI.Agent;

/// <summary>The inference format a <see cref="RequestProcessor"/> uses for prompts and parsing.</summary>
public enum InferenceFormatKind
{
    /// <summary>Compact Express notation between <c>&lt;a2ui&gt;</c> tags.</summary>
    Express,

    /// <summary>Direct JSON message arrays between <c>&lt;a2ui-json&gt;</c> tags.</summary>
    DirectJson
}