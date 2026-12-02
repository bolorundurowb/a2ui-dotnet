using A2UI.Core;

namespace A2UI.Agent;

/// <summary>Builds the prompt for an inference format bound to legacy catalogues.</summary>
public static class LegacyInferencePrompt
{
    /// <summary>Creates a legacy Direct JSON or Express prompt for the selected catalogues.</summary>
    /// <param name="format">The inference format.</param>
    /// <param name="catalogs">The active legacy catalogues in negotiation order.</param>
    /// <param name="prompt">The bound prompt on success.</param>
    /// <returns>A diagnostic if the format cannot use the given catalogues.</returns>
    public static A2uiDiagnostic? Create(InferenceFormatKind format, IReadOnlyList<LegacyCatalog> catalogs, out IAgentPrompt? prompt)
    {
        ArgumentNullException.ThrowIfNull(catalogs);
        prompt = null;
        if (catalogs.Count == 0)
            return new("CatalogError", "", "At least one active catalogue is required.");
        switch (format)
        {
            case InferenceFormatKind.DirectJson:
                prompt = DirectJsonPrompt.CreateLegacy(catalogs, "", includeSchema: true, null, null, "v0.9");
                return null;
            case InferenceFormatKind.Express:
                if (catalogs.Count != 1)
                    return new("CatalogError", "", "Legacy Express requires exactly one active catalogue.");
                var error = ExpressPrompt.CreateV091(catalogs[0].Definition, out var express);
                prompt = express;
                return error;
            default:
                throw new ArgumentOutOfRangeException(nameof(format));
        }
    }
}
