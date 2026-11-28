using A2UI.Core;

namespace A2UI.Agent;

/// <summary>Builds modular and monolithic skills for an inference format.</summary>
public static class AgentSkillGenerator
{
    /// <summary>Creates the monolithic skill for the given format and catalogs.</summary>
    /// <param name="format">The inference format.</param>
    /// <param name="catalogs">The active catalogs.</param>
    /// <param name="name">The skill name used in front matter and export path.</param>
    /// <param name="description">Optional skill description.</param>
    /// <returns>The skill file on success.</returns>
  /// <exception cref="InvalidOperationException">Prompt generation fails.</exception>
    public static SkillFile MonolithicSkill(InferenceFormatKind format, CatalogRegistry catalogs,
        string name = "a2ui", string? description = null)
    {
        var prompt = CreatePrompt(format, catalogs, null, null);
        var body = prompt.Text.Trim() + "\n";
        var desc = description ?? "Generates interactive user interface components for user requests.";
        return new($"{name}/SKILL.md", SkillFrontmatter.Block(name, desc) + body);
    }

    /// <summary>Creates a core syntax skill that contains only grammar rules.</summary>
    public static SkillFile CoreSkill(InferenceFormatKind format, CatalogRegistry catalogs,
        string name = "a2ui-core", string? description = null)
    {
        var body = format switch
        {
            InferenceFormatKind.Express => ExpressCoreBody(catalogs),
            InferenceFormatKind.DirectJson => throw new NotSupportedException("Direct JSON core skills are not generated here."),
            _ => throw new ArgumentOutOfRangeException(nameof(format))
        };
        var desc = description ?? "Core A2UI protocol instructions and syntax rules for UI generation.";
        return new($"{name}/SKILL.md", SkillFrontmatter.Block(name, desc) + body);
    }

    /// <summary>Creates a catalog-only skill.</summary>
    public static SkillFile CatalogSkill(InferenceFormatKind format, CatalogRegistry catalogs, string? catalogId = null,
        string? name = null, bool includeExamples = true)
    {
        var id = catalogId ?? catalogs.CatalogIds.First();
        var cleanName = CleanCatalogName(id);
        var skillName = name ?? $"a2ui-{cleanName}";
        var body = format switch
        {
            InferenceFormatKind.Express => ExpressPrompt.CatalogOnly(catalogs, id),
            InferenceFormatKind.DirectJson => throw new NotSupportedException(),
            _ => throw new ArgumentOutOfRangeException(nameof(format))
        };
        if (includeExamples)
        {
            var sections = CreatePrompt(format, catalogs, null, null).Text;
            var examples = ExtractExamples(sections);
            if (!string.IsNullOrEmpty(examples))
                body += $"\n\n{PromptAssembly.ExamplesHeading}{examples}";
        }

        var desc = $"UI component catalog signatures for {cleanName}. Use when building {cleanName} user interface components.";
        return new($"{skillName}/SKILL.md", SkillFrontmatter.Block(skillName, desc) + body.Trim() + "\n");
    }

    /// <summary>Creates the standard core plus per-catalog skill set.</summary>
    public static IReadOnlyList<SkillFile> SkillSet(InferenceFormatKind format, CatalogRegistry catalogs)
    {
        var skills = new List<SkillFile> { CoreSkill(format, catalogs) };
        HashSet<string> seenExamples = new(StringComparer.Ordinal);
        foreach (var id in catalogs.CatalogIds)
        {
            var catalogSkill = CatalogSkill(format, catalogs, id);
            var bodyWithoutFront = catalogSkill.Content.Split("---\n", 3)[2];
            var includeExamples = seenExamples.Add(bodyWithoutFront);
            if (!includeExamples)
                catalogSkill = CatalogSkill(format, catalogs, id, includeExamples: false);
            skills.Add(catalogSkill);
        }

        return skills;
    }

    private static IAgentPrompt CreatePrompt(InferenceFormatKind format, CatalogRegistry catalogs,
        IEnumerable<string>? examples, IEnumerable<string>? allowedMessages)
    {
        if (format == InferenceFormatKind.Express)
        {
            return ExpressPrompt.Create(catalogs, out var prompt, examples, allowedMessages) is { } error
                ? throw new InvalidOperationException(error.ToString())
                : prompt!;
        }

        return DirectJsonPrompt.Create(catalogs, out var direct, examples, allowedMessages) is { } jsonError
            ? throw new InvalidOperationException(jsonError.ToString())
            : direct!;
    }

    private static string ExpressCoreBody(CatalogRegistry catalogs)
    {
        var helpers = ExpressPrompt.BuildHelpers(catalogs);
        catalogs.TryGetDefinition(catalogs.CatalogIds.First(), out var first);
        var v10 = CatalogInference.IsAtLeastV10(first);
        var rules = ExpressPromptRules.BuildBaseRules(v10, null, CatalogInference.AgentCallableFunctions(catalogs),
            ExpressPromptSignatures.ExampleRootComponent(helpers), catalogs.CatalogIds.Count);
        if (catalogs.CatalogIds.Count > 1)
            rules += "\n\n" + ExpressPromptSignatures.MultiCatalogRules(helpers);
        var system = v10 ? ExpressPromptSignatures.SystemFunctions(true) : string.Empty;
        return (rules + (string.IsNullOrEmpty(system) ? string.Empty : "\n\n" + system)).Trim() + "\n";
    }

    private static string CleanCatalogName(string catalogId)
    {
        var raw = string.IsNullOrEmpty(catalogId) ? "basic" : catalogId;
        if (!raw.Contains('/', StringComparison.Ordinal) && !raw.Contains('\\', StringComparison.Ordinal))
            return raw.ToLowerInvariant();
        raw = raw.Replace('\\', '/');
        var parts = raw.Split('/').Where(part => part.Length > 0 && !part.EndsWith(".json", StringComparison.OrdinalIgnoreCase)).ToArray();
        if (parts.Length == 0)
            return "basic";
        var candidate = parts[^1];
        if (candidate.StartsWith('v') && parts.Length > 1)
            candidate = parts[^2];
        return candidate.ToLowerInvariant();
    }

    private static string ExtractExamples(string text)
    {
        var marker = PromptAssembly.ExamplesHeading;
        var index = text.IndexOf(marker, StringComparison.Ordinal);
        return index < 0 ? string.Empty : text[(index + marker.Length)..].Trim();
    }
}