using System.Text;
using System.Text.Json;
using A2UI.Core;

namespace A2UI.Agent;

public sealed partial class MacroExpander
{
    /// <summary>Creates an expander for A2UI 0.9 and 0.9.1 macro definitions.</summary>
    /// <param name="macros">The legacy macro definitions.</param>
    /// <param name="catalogs">The available legacy catalogues indexed by their wire IDs.</param>
    /// <param name="expander">The expander on success.</param>
    /// <param name="options">Expansion limits and recovery policy.</param>
    /// <returns>A diagnostic if a macro is invalid or targets an incompatible version.</returns>
    public static A2uiDiagnostic? CreateV091(IEnumerable<MacroDefinition> macros, IReadOnlyDictionary<string, LegacyCatalog> catalogs,
        out MacroExpander? expander, MacroExpanderOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(macros);
        ArgumentNullException.ThrowIfNull(catalogs);
        options ??= new();
        ArgumentOutOfRangeException.ThrowIfLessThan(options.MaxDepth, 1);
        ArgumentOutOfRangeException.ThrowIfLessThan(options.MaxComponents, 1);
        expander = null;
        var list = macros.ToArray();
        var names = new HashSet<(string?, string)>();
        foreach (var macro in list)
        {
            if (Check(macro, legacy: true) is { } diagnostic)
                return diagnostic;
            if (!names.Add((macro.CatalogId, macro.Name)))
                return Invalid(macro, "Macro is defined more than once in the same catalogue.");
        }
        expander = new(new CatalogRegistry(includeBasicCatalog: false), list, options, new(catalogs, StringComparer.Ordinal));
        return null;
    }

    /// <summary>Creates a legacy expander from ordered catalogue documents.</summary>
    /// <param name="macros">The legacy macro definitions.</param>
    /// <param name="catalogs">The catalogue documents, identified by their catalogue IDs.</param>
    /// <param name="expander">The expander on success.</param>
    /// <param name="options">Expansion limits and recovery policy.</param>
    /// <returns>A diagnostic for invalid, duplicate or incompatible definitions.</returns>
    public static A2uiDiagnostic? CreateV091(IEnumerable<MacroDefinition> macros, IEnumerable<JsonElement> catalogs,
        out MacroExpander? expander, MacroExpanderOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(catalogs);
        expander = null;
        var definitions = new Dictionary<string, LegacyCatalog>(StringComparer.Ordinal);
        foreach (var document in catalogs)
        {
            if (document.ValueKind != JsonValueKind.Object)
                return new("CatalogError", "", "Expected a catalogue object.");
            if (document.TryGetProperty("protocolVersion", out var version) &&
                (version.ValueKind != JsonValueKind.String || !IsLegacyVersion(version.GetString()!)))
                return new("ValidationError", "/protocolVersion", "The base catalogue targets an incompatible protocol version.");
            if (!LegacyCatalog.TryLoad(Encoding.UTF8.GetBytes(document.GetRawText()), out var catalogue, out var diagnostic))
                return diagnostic;
            var id = catalogue!.Definition.GetProperty("catalogId").GetString()!;
            if (!definitions.TryAdd(id, catalogue))
                return new("CatalogError", "/catalogId", $"Duplicate catalogue ID '{id}'.");
        }
        return CreateV091(macros, definitions, out expander, options);
    }

    /// <summary>Reads legacy transport envelopes for inference without rewriting macro or component fields.</summary>
    /// <param name="messages">The ordered legacy transport messages.</param>
    /// <param name="inference">Owned copies of the messages, in the original order.</param>
    /// <returns>A diagnostic if a message is invalid or the expander targets another protocol version.</returns>
    public A2uiDiagnostic? ToInferenceV091(IEnumerable<JsonElement> messages, out IReadOnlyList<JsonElement> inference)
    {
        inference = Array.Empty<JsonElement>();
        if (DecodeLegacyMessages(messages, out var decoded) is { } diagnostic)
            return diagnostic;
        inference = Array.AsReadOnly(decoded.Select(message => message.Envelope).ToArray());
        return null;
    }

    /// <summary>Expands macros in an ordered set of A2UI 0.9 or 0.9.1 JSON envelopes.</summary>
    /// <param name="messages">The legacy agent envelopes.</param>
    /// <param name="expanded">The owned expanded envelopes on success.</param>
    /// <param name="surfaceCatalogs">Optional catalogue IDs for surfaces created in an earlier turn.</param>
    /// <returns>A diagnostic if expansion fails.</returns>
    public A2uiDiagnostic? ExpandV091(IEnumerable<JsonElement> messages, out IReadOnlyList<JsonElement> expanded,
        IReadOnlyDictionary<string, string?>? surfaceCatalogs = null)
    {
        expanded = Array.Empty<JsonElement>();
        if (DecodeLegacyMessages(messages, out var input) is { } error)
            return error;
        if (ExpandCore(input, out var result, surfaceCatalogs) is { } diagnostic)
            return diagnostic;
        expanded = Array.AsReadOnly(result.Select(message => message.Envelope).ToArray());
        return null;
    }

    private A2uiDiagnostic? DecodeLegacyMessages(IEnumerable<JsonElement> messages, out List<WireMessage> input)
    {
        ArgumentNullException.ThrowIfNull(messages);
        input = [];
        if (!IsLegacy)
            return new("ValidationError", "/version", "Expected a legacy macro expander.");
        foreach (var message in messages)
        {
            if (message.ValueKind == JsonValueKind.Undefined)
                return new("ValidationError", "", "Expected an agent envelope.");
            if (LegacyWire.ReadAgentMessage(Encoding.UTF8.GetBytes(message.GetRawText()), out var envelope) is { } error)
                return error;
            input.Add(WireMessage.FromLegacyEnvelope(envelope));
        }
        return null;
    }

    private static bool IsLegacyVersion(string version) => version is "v0.9" or "0.9" or "v0.9.1" or "0.9.1";

    private bool TryGetDefinition(string catalogId, out JsonElement definition)
    {
        if (_legacyCatalogs is null)
            return _catalogs.TryGetDefinition(catalogId, out definition);
        if (_legacyCatalogs.TryGetValue(catalogId, out var catalog))
        {
            definition = catalog.Definition;
            return true;
        }
        definition = default;
        return false;
    }
}
