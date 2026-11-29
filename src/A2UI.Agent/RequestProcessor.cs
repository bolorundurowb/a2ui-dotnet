using System.Text.Json;
using A2UI.Core;

namespace A2UI.Agent;

/// <summary>The notation used to generate and parse responses for a request.</summary>
public enum InferenceFormat
{
    /// <summary>A2UI Express notation.</summary>
    Express,
    /// <summary>A2UI Direct JSON notation.</summary>
    DirectJson,
}

/// <summary>An ordered conversational text segment or compiled UI block.</summary>
/// <param name="Text">The conversational text, or null for a UI block.</param>
/// <param name="Messages">The compiled UI messages, or null for a text segment.</param>
public sealed record InferenceResponsePart(string? Text, IReadOnlyList<WireMessage>? Messages);

/// <summary>A request configuration binding the same negotiated catalogs to prompts and parsing.</summary>
public sealed class RequestProcessor
{
    private readonly CatalogRegistry _catalogs;
    private readonly DirectJsonPrompt? _directJsonPrompt;

    private RequestProcessor(CatalogRegistry catalogs, DirectJsonPrompt? directJson, ExpressPrompt? express) =>
        (_catalogs, _directJsonPrompt, ExpressPrompt) = (catalogs, directJson, express);

    /// <summary>The selected inference format.</summary>
    public InferenceFormat Format => ExpressPrompt is null ? InferenceFormat.DirectJson : InferenceFormat.Express;

    /// <summary>The Direct JSON prompt for the negotiated or fixed catalogs.</summary>
    /// <exception cref="InvalidOperationException">The configured format is Express.</exception>
    public DirectJsonPrompt Prompt => _directJsonPrompt ??
        throw new InvalidOperationException("This request processor uses Express.");

    /// <summary>The Express prompt when the configured format is Express, otherwise null.</summary>
    public ExpressPrompt? ExpressPrompt { get; }

    /// <summary>The prompt for the configured format and its active catalogs.</summary>
    public string PromptText => ExpressPrompt?.Text ?? Prompt.Text;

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

        if (Format == InferenceFormat.Express)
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
    /// <param name="functions">Host functions associated with the selected catalogs.</param>
    /// <param name="onAction">Optional callback for validated actions.</param>
    /// <param name="onError">Optional callback for validated renderer errors.</param>
    /// <param name="onRendererFunctionResponse">Optional callback for validated renderer function responses.</param>
    /// <returns>The inbound message processor.</returns>
    public RendererMessageProcessor CreateMessageProcessor(AgentFunctions? functions = null,
        RendererMessageHandler? onAction = null, RendererMessageHandler? onError = null,
        RendererMessageHandler? onRendererFunctionResponse = null) =>
        new(_catalogs, functions, onAction, onError, onRendererFunctionResponse);

    /// <summary>Creates a conversation-local client that checks renderer function calls against the selected catalogs.</summary>
    /// <param name="maxPendingCalls">The maximum number of concurrent calls. The default is 256.</param>
    /// <param name="defaultTimeout">The per-call timeout when none is specified. The default is 30 seconds.</param>
    /// <param name="timeProvider">The clock for call timeouts. Defaults to <see cref="TimeProvider.System"/>.</param>
    /// <returns>The client. Deliver decoded replies via <see cref="RendererFunctionClient.TryHandleResponse"/>.</returns>
    public RendererFunctionClient CreateRendererFunctionClient(int maxPendingCalls = 256, TimeSpan? defaultTimeout = null,
        TimeProvider? timeProvider = null) => new(_catalogs, maxPendingCalls, defaultTimeout, timeProvider);

    /// <summary>Negotiates a request against renderer capabilities.</summary>
    /// <param name="registered">The configured catalog registry.</param>
    /// <param name="capabilities">The required renderer capabilities.</param>
    /// <param name="acceptInline">Whether the host accepts validated inline catalogs.</param>
    /// <param name="processor">The resulting request configuration.</param>
    /// <param name="examples">Ordered example batches, validated against the selected catalogs.</param>
    /// <returns>A diagnostic when negotiation or example validation fails.</returns>
    public static A2uiDiagnostic? Negotiate(CatalogRegistry registered, JsonElement capabilities, bool acceptInline,
        out RequestProcessor? processor, IEnumerable<string>? examples = null) =>
        Negotiate(registered, capabilities, out processor, InferenceFormat.DirectJson,
            allowInlineCatalogs: acceptInline, examples: examples);

    /// <summary>Negotiates a request against renderer capabilities for the chosen inference format.</summary>
    /// <param name="registered">The configured catalog registry.</param>
    /// <param name="capabilities">The required renderer capabilities.</param>
    /// <param name="processor">The resulting request configuration.</param>
    /// <param name="format">The host's usual inference format. Defaults to Express.</param>
    /// <param name="formatOverride">A format override for this request.</param>
    /// <param name="allowInlineCatalogs">Whether the host accepts validated inline catalogs.</param>
    /// <param name="examples">Ordered example batches, validated against the selected catalogs.</param>
    /// <returns>A diagnostic when negotiation or example validation fails.</returns>
    public static A2uiDiagnostic? Negotiate(CatalogRegistry registered, JsonElement capabilities, out RequestProcessor? processor,
        InferenceFormat format = InferenceFormat.Express, InferenceFormat? formatOverride = null, bool allowInlineCatalogs = false,
        IEnumerable<string>? examples = null)
    {
        processor = null;
        if (capabilities.ValueKind is JsonValueKind.Undefined or JsonValueKind.Null)
            return new("CatalogError", "", "Renderer capabilities are required for negotiation.");
        return Create(registered, capabilities, allowInlineCatalogs, formatOverride ?? format, examples, out processor);
    }

    /// <summary>Creates a fixed-format configuration using all registered catalogs.</summary>
    /// <param name="registered">The configured catalog registry.</param>
    /// <param name="processor">The resulting request configuration.</param>
    /// <param name="examples">Ordered example batches.</param>
    /// <returns>A diagnostic when catalog or example validation fails.</returns>
    public static A2uiDiagnostic? Fixed(CatalogRegistry registered, out RequestProcessor? processor,
        IEnumerable<string>? examples = null) => Fixed(registered, InferenceFormat.DirectJson, out processor, examples);

    /// <summary>Creates a configuration using all registered catalogs for the chosen inference format.</summary>
    /// <param name="registered">The configured catalog registry.</param>
    /// <param name="format">The selected inference format.</param>
    /// <param name="processor">The resulting request configuration.</param>
    /// <param name="examples">Ordered example batches.</param>
    /// <returns>A diagnostic when catalog or example validation fails.</returns>
    public static A2uiDiagnostic? Fixed(CatalogRegistry registered, InferenceFormat format, out RequestProcessor? processor,
        IEnumerable<string>? examples = null) => Create(registered, default, false, format, examples, out processor);

    private static A2uiDiagnostic? Create(CatalogRegistry registered, JsonElement capabilities, bool acceptInline, InferenceFormat format,
        IEnumerable<string>? examples, out RequestProcessor? processor)
    {
        processor = null;
        if (!CatalogNegotiation.TryResolve(registered, capabilities, acceptInline, out var active, out var diagnostic))
            return diagnostic;
        switch (format)
        {
            case InferenceFormat.DirectJson:
                if (DirectJsonPrompt.Create(active!, out var direct, examples) is { } directError)
                    return directError;
                processor = new(active!, direct, null);
                break;
            case InferenceFormat.Express:
                if (ExpressPrompt.Create(active!, out var express, examples) is { } expressError)
                    return expressError;
                processor = new(active!, null, express);
                break;
            default:
                return new("ValidationError", "", "Unsupported inference format.");
        }
        return null;
    }
}
