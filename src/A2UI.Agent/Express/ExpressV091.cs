using System.Text;
using System.Text.Json;
using A2UI.Core;

namespace A2UI.Agent;

public static partial class Express
{
    /// <summary>Compiles Express using one legacy surface catalogue.</summary>
    /// <param name="raw">The unwrapped Express source.</param>
    /// <param name="catalog">The catalogue for the surface and its components.</param>
    /// <param name="messages">The owned legacy agent envelopes on success.</param>
    /// <param name="surfaceId">The surface ID when the source supplies none.</param>
    /// <param name="version">The legacy wire spelling to emit.</param>
    /// <returns>A diagnostic if the source cannot be compiled or validated.</returns>
    public static A2uiDiagnostic? CompileV091(string raw, LegacyCatalog catalog, out IReadOnlyList<JsonElement> messages,
        string surfaceId = DefaultSurfaceId, string version = "v0.9")
    {
        ArgumentNullException.ThrowIfNull(raw);
        ArgumentNullException.ThrowIfNull(catalog);
        ArgumentNullException.ThrowIfNull(surfaceId);
        messages = Array.Empty<JsonElement>();
        if (version is not ("v0.9" or "v0.9.1"))
            return new("ValidationError", "/version", "Expected a legacy Express version.");

        var id = catalog.Definition.GetProperty("catalogId").GetString()!;
        try
        {
            var compiler = new ExpressCompiler([(id, catalog.Definition)], version);
            var result = new List<JsonElement>();
            foreach (var item in compiler.Compile(raw, surfaceId))
            {
                if (LegacyWire.ReadAgentMessage(PlainJson.ToUtf8(item), out var envelope) is { } error)
                    return error;
                if (envelope.TryGetProperty("updateComponents", out var update))
                    foreach (var component in update.GetProperty("components").EnumerateArray())
                        if (catalog.ValidateComponent(component) is { } componentError)
                            return componentError with { Code = "ValidationError" };
                result.Add(envelope);
            }
            messages = result.AsReadOnly();
            return null;
        }
        catch (ExpressException error)
        {
            return new(error.Code, "", error.Message);
        }
    }

    /// <summary>Writes legacy agent envelopes as Express statements.</summary>
    /// <param name="messages">The ordered legacy agent messages.</param>
    /// <param name="catalog">The catalogue used to interpret component properties.</param>
    /// <param name="text">The generated Express source.</param>
    /// <returns>A diagnostic if the messages cannot be represented.</returns>
    public static A2uiDiagnostic? DecompileV091(IEnumerable<JsonElement> messages, LegacyCatalog catalog, out string text)
    {
        ArgumentNullException.ThrowIfNull(messages);
        ArgumentNullException.ThrowIfNull(catalog);
        text = string.Empty;
        var validated = new List<PlainMap>();
        foreach (var message in messages)
        {
            if (message.ValueKind != JsonValueKind.Object)
                return new("ValidationError", "", "Expected a legacy message object.");
            if (LegacyWire.ReadAgentMessage(Encoding.UTF8.GetBytes(message.GetRawText()), out var envelope) is { } error)
                return error;
            validated.Add((PlainMap)PlainJson.FromElement(envelope)!);
        }
        try
        {
            var id = catalog.Definition.GetProperty("catalogId").GetString()!;
            text = new ExpressDecompiler([(id, catalog.Definition)], legacy: true).Decompile(validated);
            return null;
        }
        catch (ExpressException error)
        {
            return new(error.Code, "", error.Message);
        }
    }
}
