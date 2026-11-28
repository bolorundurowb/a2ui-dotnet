using System.Text.Json;
using A2UI.Core;
using Microsoft.AspNetCore.Components.Rendering;

namespace A2UI.Renderer.Blazor;

/// <summary>Maps resolved A2UI accessibility metadata onto HTML ARIA attributes.</summary>
public static class AccessibilityAttributes
{
    /// <summary>Adds <c>aria-*</c> attributes from <see cref="ResolvedNode.Accessibility"/>.</summary>
  /// <param name="builder">The render tree builder.</param>
  /// <param name="sequence">The sequence reference. It advances after each attribute.</param>
  /// <param name="node">The node whose accessibility values should be applied.</param>
    public static void Apply(RenderTreeBuilder builder, ref int sequence, ResolvedNode node)
    {
        if (node.Accessibility is not { } accessibility)
            return;

        if (TryReadString(accessibility, "label", out var label))
            builder.AddAttribute(sequence++, "aria-label", label);
        if (TryReadString(accessibility, "description", out var description))
            builder.AddAttribute(sequence++, "aria-description", description);
        if (TryReadString(accessibility, "live", out var live))
            builder.AddAttribute(sequence++, "aria-live", live);
        if (accessibility.TryGetProperty("hidden", out var hidden) && hidden.ValueKind == JsonValueKind.True)
            builder.AddAttribute(sequence++, "aria-hidden", "true");
    }

    private static bool TryReadString(JsonElement attributes, string name, out string value)
    {
        value = "";
        if (!attributes.TryGetProperty(name, out var element) || element.ValueKind != JsonValueKind.String)
            return false;
        var text = element.GetString();
        if (string.IsNullOrEmpty(text))
            return false;
        value = text;
        return true;
    }
}