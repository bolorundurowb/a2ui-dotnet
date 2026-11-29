namespace A2UI.Agent;

/// <summary>Assembles prompt sections from an inference-format generator.</summary>
internal static class PromptAssembly
{
    internal const string ExamplesHeading = "### Examples:\n\n";

    /// <summary>Builds the instruction text from base rules, catalog sections and examples.</summary>
    internal static string Assemble(ExpressPromptSections sections)
    {
        var parts = new List<string>();
        if (!string.IsNullOrEmpty(sections.BaseRules))
            parts.Add(sections.BaseRules);
        if (!string.IsNullOrEmpty(sections.CatalogInstructions))
            parts.Add(sections.CatalogInstructions);
        if (!string.IsNullOrEmpty(sections.Examples))
            parts.Add(ExamplesHeading + sections.Examples);
        return string.Join("\n\n", parts);
    }
}

/// <summary>Sections produced while rendering an Express prompt.</summary>
internal readonly record struct ExpressPromptSections(string BaseRules, string CatalogInstructions, string Examples);