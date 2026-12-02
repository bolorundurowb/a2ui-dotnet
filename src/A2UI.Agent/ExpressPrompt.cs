using System.Text;
using System.Text.Json;
using A2UI.Core;

namespace A2UI.Agent;

/// <summary>Express inference-format instructions and skills for active catalogs.</summary>
public sealed class ExpressPrompt : IAgentPrompt
{
    private readonly string _text;

    private ExpressPrompt(string text) => _text = text;

    /// <inheritdoc />
    public string Text => _text;

    /// <inheritdoc />
    public string ToSkill() =>
        "---\nname: a2ui\ndescription: Generate A2UI Express responses.\n---\n\n" + _text.Trim() + "\n";

    /// <inheritdoc />
    public SkillFile ToSkillFile() => new("a2ui/SKILL.md", ToSkill());

    /// <summary>Builds Express instructions for the active catalogs and validates examples.</summary>
    /// <param name="catalogs">The active catalog definitions in negotiation order.</param>
    /// <param name="prompt">The rendered prompt on success.</param>
    /// <param name="examples">Optional example message batches in JSON form.</param>
    /// <param name="allowedMessages">Optional allowlist of envelope kinds.</param>
    /// <returns>A diagnostic when catalog validation or example compilation fails.</returns>
    public static A2uiDiagnostic? Create(CatalogRegistry catalogs, out ExpressPrompt? prompt,
        IEnumerable<string>? examples = null, IEnumerable<string>? allowedMessages = null)
    {
        ArgumentNullException.ThrowIfNull(catalogs);
        prompt = null;
        if (catalogs.CatalogIds.Count == 0)
            return new A2uiDiagnostic("CatalogError", "", "At least one active catalog is required.");
        if (CatalogInference.CheckMixedCatalogs(catalogs) is { } mixed)
            return mixed;

        catalogs.TryGetDefinition(catalogs.CatalogIds.First(), out var first);
        var v10 = CatalogInference.IsAtLeastV10(first);
        var helpers = new Dictionary<string, CatalogHelper>(StringComparer.Ordinal);
        var definitions = new Dictionary<string, JsonElement>(StringComparer.Ordinal);
        foreach (var id in catalogs.CatalogIds)
        {
            catalogs.TryGetDefinition(id, out var definition);
            definitions[id] = definition;
            helpers[id] = new CatalogHelper(id, definition);
        }

        var callable = CatalogInference.AgentCallableFunctions(catalogs);
        var rootComponent = ExpressPromptSignatures.ExampleRootComponent(helpers);
        var baseRules = ExpressPromptRules.BuildBaseRules(v10, allowedMessages?.ToArray(), callable, rootComponent, catalogs.CatalogIds.Count);
        if (catalogs.CatalogIds.Count > 1 && AllowsMessagesForMultiCatalog(allowedMessages))
            baseRules = RenumberWithMultiCatalog(baseRules, ExpressPromptSignatures.MultiCatalogRules(helpers));

        var catalogSections = new StringBuilder();
        if (catalogs.CatalogIds.Count == 1)
        {
            var id = catalogs.CatalogIds.First();
            catalogSections.Append(ExpressPromptSignatures.CatalogSection(helpers[id], catalogs, id, definitions[id]));
        }
        else
        {
            foreach (var id in catalogs.CatalogIds)
            {
                if (catalogSections.Length > 0)
                    catalogSections.Append("\n\n");
                catalogSections.Append("# Catalog `").Append(id).Append("`\n\n");
                catalogSections.Append(ExpressPromptSignatures.CatalogSection(helpers[id], catalogs, id, definitions[id]));
            }
        }

        var sections = new List<string> { baseRules };
        if (v10)
        {
            var system = ExpressPromptSignatures.SystemFunctions(true);
            if (!string.IsNullOrEmpty(system))
                sections[0] += "\n\n" + system;
        }

        if (catalogSections.Length > 0)
            sections.Add(catalogSections.ToString());

        if (examples is not null)
        {
            var blocks = new List<string>();
            foreach (var example in examples)
            {
                if (DirectJson.Compile(example, catalogs, out var batch) is { } error)
                    return error;
                if (allowedMessages is not null)
                {
                    var allow = allowedMessages.ToHashSet(StringComparer.Ordinal);
                    if (batch.Any(message => !allow.Contains(message.Kind)))
                        return new A2uiDiagnostic("ValidationError", "", "Example uses a disabled message kind.");
                }
                if (Express.Decompile(batch, catalogs, out var text) is { } decompile)
                    return decompile;
                blocks.Add(Express.Wrap([new ExpressPart(text.ReplaceLineEndings("\n").Trim(), true)]));
            }
            if (blocks.Count > 0)
                sections.Add(PromptAssembly.ExamplesHeading + string.Join("\n\n", blocks));
        }

        prompt = new(string.Join("\n\n", sections.Where(s => !string.IsNullOrWhiteSpace(s))));
        return null;
    }

    /// <summary>Builds Express syntax and catalogue signatures for an A2UI 0.9 or 0.9.1 catalogue.</summary>
    /// <param name="catalogue">The active legacy catalogue definition.</param>
    /// <param name="prompt">The rendered snippet on success.</param>
    /// <returns>A diagnostic if the catalogue lacks the expected legacy metadata or schema maps.</returns>
    public static A2uiDiagnostic? CreateV091(JsonElement catalogue, out ExpressPrompt? prompt)
    {
        prompt = null;
        if (catalogue.ValueKind != JsonValueKind.Object)
            return new("CatalogError", "", "Expected a catalogue object.");
        if (catalogue.TryGetProperty("protocolVersion", out var version) &&
            (version.ValueKind != JsonValueKind.String || version.GetString() is not ("0.9" or "v0.9" or "0.9.1" or "v0.9.1")))
            return new("CatalogError", "/protocolVersion", "Expected an A2UI 0.9 or 0.9.1 catalogue.");
        if (!catalogue.TryGetProperty("catalogId", out var id) || id.ValueKind != JsonValueKind.String ||
            string.IsNullOrWhiteSpace(id.GetString()))
            return new("CatalogError", "/catalogId", "Expected a catalogue ID.");
        foreach (var map in new[] { "components", "functions" })
            if (catalogue.TryGetProperty(map, out var definitions) &&
                (definitions.ValueKind != JsonValueKind.Object ||
                 definitions.EnumerateObject().Any(entry => entry.Value.ValueKind != JsonValueKind.Object)))
                return new("CatalogError", "/" + map, "Expected a map of schema objects.");

        var catalogueId = id.GetString()!;
        var helper = new CatalogHelper(catalogueId, catalogue);
        var helpers = new Dictionary<string, CatalogHelper>(StringComparer.Ordinal) { [catalogueId] = helper };
        var root = ExpressPromptSignatures.ExampleRootComponent(helpers);
        var rules = ExpressPromptRules.BuildBaseRules(false, null, [], root, 1);
        prompt = new(rules + "\n\n" + ExpressPromptSignatures.CatalogSection(helper));
        return null;
    }

    internal ExpressPromptSections ReadSections() =>
        new(SplitBase(Text), SplitCatalog(Text), SplitExamples(Text));

    internal static string CoreSyntax(CatalogRegistry catalogs) =>
        ExpressPromptRules.BuildBaseRules(
            CatalogInference.IsAtLeastV10(catalogs.TryGetDefinition(catalogs.CatalogIds.First(), out var first) ? first : default),
            null,
            CatalogInference.AgentCallableFunctions(catalogs),
            ExpressPromptSignatures.ExampleRootComponent(BuildHelpers(catalogs)),
            catalogs.CatalogIds.Count);

    internal static string CatalogOnly(CatalogRegistry catalogs, string? catalogId = null)
    {
        var helpers = BuildHelpers(catalogs);
        var id = catalogId ?? catalogs.CatalogIds.First();
        catalogs.TryGetDefinition(id, out var definition);
        return ExpressPromptSignatures.CatalogSection(helpers[id], catalogs, id, definition);
    }

    internal static Dictionary<string, CatalogHelper> BuildHelpers(CatalogRegistry catalogs)
    {
        var helpers = new Dictionary<string, CatalogHelper>(StringComparer.Ordinal);
        foreach (var id in catalogs.CatalogIds)
        {
            catalogs.TryGetDefinition(id, out var definition);
            helpers[id] = new CatalogHelper(id, definition);
        }

        return helpers;
    }

    private static string RenumberWithMultiCatalog(string baseRules, string multiRules) =>
        ExpressPromptRulesRenumber(baseRules + "\n\n" + multiRules);

    private static string ExpressPromptRulesRenumber(string text)
    {
        var index = 0;
        return System.Text.RegularExpressions.Regex.Replace(text, @"(?<=\n\n)(\d+\. )([^\n]*(?:\n(?!\n)[^\n]*)*)",
            match =>
            {
                index++;
                var oldPrefix = match.Groups[1].Value;
                var body = match.Groups[2].Value;
                var newPrefix = $"{index}. ";
                if (oldPrefix.Length != newPrefix.Length)
                    body = System.Text.RegularExpressions.Regex.Replace(body, @"\n(?!\n)", "\n" + new string(' ', newPrefix.Length));
                return newPrefix + body;
            },
            System.Text.RegularExpressions.RegexOptions.Multiline);
    }

    private static string SplitBase(string text)
    {
        var signatures = text.IndexOf("## Positional Component Signatures", StringComparison.Ordinal);
        if (signatures < 0)
            return text;
        return text[..signatures].TrimEnd();
    }

    private static string SplitCatalog(string text)
    {
        var start = text.IndexOf("## Positional Component Signatures", StringComparison.Ordinal);
        if (start < 0)
            return string.Empty;
        var examples = text.IndexOf(PromptAssembly.ExamplesHeading, StringComparison.Ordinal);
        if (examples < 0)
            return text[start..].Trim();
        return text[start..examples].Trim();
    }

    private static bool AllowsMessagesForMultiCatalog(IEnumerable<string>? allowedMessages)
    {
        if (allowedMessages is null)
            return true;
        foreach (var name in allowedMessages)
            if (name is "createSurface" or "CreateSurfaceMessage" or "updateComponents" or "UpdateComponentsMessage"
                or "updateDataModel" or "UpdateDataModelMessage")
                return true;
        return false;
    }

    private static string SplitExamples(string text)
    {
        var start = text.IndexOf(PromptAssembly.ExamplesHeading, StringComparison.Ordinal);
        if (start < 0)
            return string.Empty;
        return text[(start + PromptAssembly.ExamplesHeading.Length)..].Trim();
    }
}