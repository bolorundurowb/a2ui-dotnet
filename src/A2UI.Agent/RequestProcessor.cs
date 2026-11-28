using System.Text.Json;
using A2UI.Core;

namespace A2UI.Agent;

/// <summary>Binds negotiated catalogs to prompts, parsing and inbound message handling.</summary>
public sealed class RequestProcessor
{
    private readonly CatalogRegistry _catalogs;
    private readonly InferenceFormatKind _format;

    private RequestProcessor(CatalogRegistry catalogs, IAgentPrompt prompt, InferenceFormatKind format) =>
        (_catalogs, Prompt, _format) = (catalogs, prompt, format);

    /// <summary>The default inference format used when a caller does not specify one.</summary>
    public static InferenceFormatKind DefaultFormat { get; set; } = InferenceFormatKind.Express;

    /// <summary>The prompt for the negotiated or fixed catalogs.</summary>
    public IAgentPrompt Prompt { get; }

    /// <summary>The inference format bound to this processor.</summary>
    public InferenceFormatKind Format => _format;

    /// <summary>The selected catalogs in preference order.</summary>
    public IReadOnlyCollection<string> CatalogIds => _catalogs.CatalogIds;

    /// <summary>Returns a selected catalog definition, including any pruning.</summary>
    /// <param name="id">Catalog identifier.</param>
    /// <param name="definition">The active definition on success.</param>
    /// <returns>Whether the catalog was selected.</returns>
    public bool TryGetCatalog(string id, out JsonElement definition) => _catalogs.TryGetDefinition(id, out definition);

    /// <summary>Starts an isolated mirror for processing responses in one conversation.</summary>
    /// <returns>The fresh renderer state bound to the selected catalogs.</returns>
    public RendererState CreateSession() => new(_catalogs);

    /// <summary>Starts an isolated mirror with a component definition limit per surface.</summary>
    /// <param name="maxComponentsPerSurface">The positive limit on component definitions per surface.</param>
    /// <returns>The fresh renderer state bound to the selected catalogs.</returns>
    /// <exception cref="ArgumentOutOfRangeException">The component limit is not positive.</exception>
    public RendererState CreateSession(int maxComponentsPerSurface) => new(_catalogs, maxComponentsPerSurface);

    /// <summary>Creates a processor for messages sent by the renderer with the selected catalogs.</summary>
    public RendererMessageProcessor CreateMessageProcessor(AgentFunctions? functions = null,
        RendererMessageHandler? onAction = null, RendererMessageHandler? onError = null,
        RendererMessageHandler? onRendererFunctionResponse = null) =>
        new(_catalogs, functions, onAction, onError, onRendererFunctionResponse);

    /// <summary>Creates a conversation-local client that checks renderer function calls against the selected catalogs.</summary>
    public RendererFunctionClient CreateRendererFunctionClient(int maxPendingCalls = 256, TimeSpan? defaultTimeout = null,
        TimeProvider? timeProvider = null) => new(_catalogs, maxPendingCalls, defaultTimeout, timeProvider);

    /// <summary>Negotiates a request against renderer capabilities.</summary>
    public static A2uiDiagnostic? Negotiate(CatalogRegistry registered, JsonElement capabilities, bool acceptInline,
        out RequestProcessor? processor, IEnumerable<string>? examples = null,
        InferenceFormatKind? format = null, InferenceFormatKind? formatOverride = null)
    {
        processor = null;
        if (capabilities.ValueKind is JsonValueKind.Undefined or JsonValueKind.Null)
            return new("CatalogError", "", "Renderer capabilities are required for negotiation.");
        return Create(registered, capabilities, acceptInline, examples, out processor, format, formatOverride);
    }

    /// <summary>Creates a fixed-format configuration using all registered catalogs.</summary>
    public static A2uiDiagnostic? Fixed(CatalogRegistry registered, out RequestProcessor? processor,
        IEnumerable<string>? examples = null, InferenceFormatKind? format = null,
        InferenceFormatKind? formatOverride = null) =>
        Create(registered, default, false, examples, out processor, format, formatOverride);

    private static A2uiDiagnostic? Create(CatalogRegistry registered, JsonElement capabilities, bool acceptInline,
        IEnumerable<string>? examples, out RequestProcessor? processor, InferenceFormatKind? format,
        InferenceFormatKind? formatOverride)
    {
        processor = null;
        if (!CatalogNegotiation.TryResolve(registered, capabilities, acceptInline, out var active, out var diagnostic))
            return diagnostic;
        var effective = formatOverride ?? format ?? DefaultFormat;
        if (effective == InferenceFormatKind.Express && CatalogInference.CheckMixedCatalogs(active!) is { } mixed)
            return mixed;
        if (effective == InferenceFormatKind.Express)
        {
            if (ExpressPrompt.Create(active!, out var express, examples) is { } expressError)
                return expressError;
            processor = new(active!, express!, effective);
            return null;
        }

        if (DirectJsonPrompt.Create(active!, out var prompt, examples) is { } error)
            return error;
        processor = new(active!, prompt!, effective);
        return null;
    }
}
