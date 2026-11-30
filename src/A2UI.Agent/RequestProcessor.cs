using System.Text.Json;
using System.Text.Json.Nodes;
using A2UI.Core;

namespace A2UI.Agent;

/// <summary>An ordered conversational text segment or compiled UI block.</summary>
/// <param name="Text">The conversational text, or null for a UI block.</param>
/// <param name="Messages">The compiled UI messages, or null for a text segment.</param>
public sealed record InferenceResponsePart(string? Text, IReadOnlyList<WireMessage>? Messages);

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

    /// <summary>Opens an answer on the renderer state using the selected inference format.</summary>
    /// <param name="renderer">The state in which the answer renders its surface messages.</param>
    /// <param name="answer">The new answer if the renderer and request use the same active catalogs.</param>
    /// <returns>A catalog diagnostic on mismatch, or null on success.</returns>
    public A2uiDiagnostic? OpenStreamedAnswer(RendererState renderer, out StreamedAnswer? answer)
    {
        ArgumentNullException.ThrowIfNull(renderer);
        answer = null;
        if (!ReferenceEquals(renderer.Catalogs, _catalogs))
        {
            if (!CatalogIds.SequenceEqual(renderer.Catalogs.CatalogIds, StringComparer.Ordinal))
                return new("CatalogError", "", "The renderer and request use different catalogs or catalog order.");
            foreach (var id in CatalogIds)
            {
                if (!_catalogs.TryGetDefinition(id, out var active) ||
                    !renderer.Catalogs.TryGetDefinition(id, out var registered) ||
                    !JsonNode.DeepEquals(JsonNode.Parse(active.GetRawText()), JsonNode.Parse(registered.GetRawText())))
                    return new("CatalogError", "", $"The renderer and request use different definitions for catalog '{id}'.");
            }
        }
        answer = new(renderer, Format);
        return null;
    }

    /// <summary>Compiles and prepares a complete response using this request's selected format.</summary>
    /// <param name="response">The complete model response.</param>
    /// <param name="state">The conversation mirror, created by this request processor.</param>
    /// <param name="parts">Ordered text and UI parts, or their decoded prefix on failure.</param>
    /// <param name="turn">A validated transaction on success. Commit it before sending its UI messages.</param>
    /// <param name="wrapped">Whether the response uses the format's sentinel tags.</param>
    /// <param name="cancellationToken">Cancels processing before commit.</param>
    /// <returns>A parse or validation diagnostic, or null on success.</returns>
    /// <exception cref="ArgumentException">The conversation mirror uses a different catalog registry.</exception>
    public A2uiDiagnostic? ParseResponse(string response, RendererState state, out IReadOnlyList<InferenceResponsePart> parts,
        out RendererTurn? turn, bool wrapped = true, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(state);
        if (!ReferenceEquals(state.Catalogs, _catalogs))
            throw new ArgumentException("Use a session created by this request processor.", nameof(state));

        if (Format == InferenceFormatKind.Express)
        {
            var diagnostic = Express.ParseResponse(response, state, out var expressParts, out turn, wrapped,
                cancellationToken: cancellationToken);
            parts = Array.AsReadOnly(expressParts.Select(part => new InferenceResponsePart(part.Text, part.Messages)).ToArray());
            return diagnostic;
        }
        else
        {
            var diagnostic = DirectJson.ParseResponse(response, state, out var directParts, out turn, wrapped, cancellationToken);
            parts = Array.AsReadOnly(directParts.Select(part => new InferenceResponsePart(part.Text, part.Messages)).ToArray());
            return diagnostic;
        }
    }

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
