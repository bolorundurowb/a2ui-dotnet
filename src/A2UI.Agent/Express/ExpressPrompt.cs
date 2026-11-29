using System.Text.RegularExpressions;
using A2UI.Core;

namespace A2UI.Agent;

/// <summary>Instructions, examples and skills for the active A2UI Express catalogs.</summary>
public sealed partial class ExpressPrompt
{
    private const string ExamplesHeading = "## Examples\n\n";
    private static readonly Lazy<string> Rules = new(ReadRules);
    private readonly string _core;
    private readonly IReadOnlyDictionary<string, string> _catalogs;
    private readonly string _examples;

    private ExpressPrompt(string core, IReadOnlyDictionary<string, string> catalogs, string examples)
    {
        (_core, _catalogs, _examples) = (core, catalogs, examples);
        var sections = new List<string> { core };
        foreach (var (id, description) in catalogs)
            sections.Add(catalogs.Count == 1 ? description : $"# Catalog `{id}`\n\n{description}");
        if (examples.Length > 0)
            sections.Add(ExamplesHeading + examples);
        Text = string.Join("\n\n", sections);
    }

    /// <summary>The assembled system prompt.</summary>
    public string Text { get; }

    /// <summary>Creates a complete skill with the same body as <see cref="Text"/>.</summary>
    /// <returns>The skill and its relative export path.</returns>
    public SkillFile ToSkillFile() =>
        Skill("a2ui", "Generates interactive user interface components for user requests.", Text);

    /// <summary>Creates a skill containing the Express grammar rules.</summary>
    /// <returns>The core skill and its relative export path.</returns>
    public SkillFile ToCoreSkillFile() =>
        Skill("a2ui-core", "Core A2UI protocol instructions and syntax rules for UI generation.", _core);

    /// <summary>Creates a skill containing the selected catalog signatures and supplied examples.</summary>
    /// <param name="catalogId">The active catalog identifier.</param>
    /// <returns>The catalog skill and its relative export path.</returns>
    /// <exception cref="ArgumentException">The catalog is not active.</exception>
    public SkillFile ToCatalogSkillFile(string catalogId)
    {
        if (!_catalogs.TryGetValue(catalogId, out var description))
            throw new ArgumentException("The catalog is not active.", nameof(catalogId));
        return CatalogSkill(catalogId, description, _examples);
    }

    /// <summary>Creates a core syntax skill and one skill per active catalog, in catalog order.</summary>
    /// <returns>The modular skill files.</returns>
    public IReadOnlyList<SkillFile> ToSkillFiles()
    {
        var files = new List<SkillFile> { ToCoreSkillFile() };
        var paths = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { files[0].FileName };
        foreach (var (id, description) in _catalogs)
            files.Add(CatalogSkill(id, description, files.Count == 1 ? _examples : "", paths));
        return files.AsReadOnly();
    }

    /// <summary>Creates instructions for the active catalogs and validates example message batches.</summary>
    /// <param name="catalogs">The active, possibly pruned catalog definitions.</param>
    /// <param name="prompt">The generated prompt on success.</param>
    /// <param name="examples">Optional JSON message batches, in presentation order.</param>
    /// <param name="allowedMessages">Optional allowlist of envelope kinds.</param>
    /// <returns>A diagnostic when a catalog or example is invalid.</returns>
    public static A2uiDiagnostic? Create(CatalogRegistry catalogs, out ExpressPrompt? prompt,
        IEnumerable<string>? examples = null, IEnumerable<string>? allowedMessages = null)
    {
        ArgumentNullException.ThrowIfNull(catalogs);
        prompt = null;
        if (catalogs.CatalogIds.Count == 0)
            return new("CatalogError", "", "At least one active catalog is required.");

        var allowed = allowedMessages?.ToHashSet(StringComparer.Ordinal);
        var rendered = new List<string>();
        foreach (var example in examples ?? [])
        {
            if (DirectJson.Compile(example, catalogs, out var messages) is { } invalid)
                return invalid;
            if (messages.Any(message => !AllowsMessage(allowed, message.Kind)))
                return new("ValidationError", "", "Example uses a disabled message kind.");
            if (Express.Decompile(messages, catalogs, out var notation) is { } error)
                return error;
            rendered.Add(Express.Wrap([new(notation, true)]));
        }

        var helpers = new List<CatalogHelper>();
        foreach (var id in catalogs.CatalogIds)
        {
            catalogs.TryGetDefinition(id, out var definition);
            helpers.Add(new(id, definition));
        }
        var descriptions = helpers.ToDictionary(helper => helper.CatalogId,
            helper => ExpressPromptCatalog.Render(helper, catalogs, allowed), StringComparer.Ordinal);
        prompt = new(RenderRules(helpers, allowed), descriptions, string.Join("\n\n", rendered));
        return null;
    }

    internal static bool AllowsMessage(ISet<string>? allowlist, string kind) =>
        allowlist is null || allowlist.Contains(kind) ||
        allowlist.Contains(char.ToUpperInvariant(kind[0]) + kind[1..] + "Message");

    private static string RenderRules(IReadOnlyList<CatalogHelper> catalogs, HashSet<string>? allowed)
    {
        const string systemHeading = "\n\n## System Functions";
        var systemStart = Rules.Value.IndexOf(systemHeading, StringComparison.Ordinal);
        var grammar = Rules.Value[..systemStart];
        var root = catalogs.SelectMany(catalog => catalog.Components.Keys.Select(name => (catalog, name))).ToArray();
        var rootName = root.FirstOrDefault(component => component.catalog.GetComponentProperties(component.name)
            .Any(property => component.catalog.GetPropertyType(component.name, property) == "Child")).name
            ?? root.FirstOrDefault().name ?? "ComponentName";
        grammar = grammar.Replace("root = Card(...)", $"root = {rootName}(...)", StringComparison.Ordinal);

        var creates = AllowsMessage(allowed, "createSurface");
        var components = creates || AllowsMessage(allowed, "updateComponents");
        var data = AllowsMessage(allowed, "updateDataModel");
        var callables = AllowsMessage(allowed, "callRendererFunction")
            ? catalogs.SelectMany(catalog => catalog.Functions)
                .Where(function => function.Value is PlainMap schema && schema.Get("requiresUserActivation") is not true &&
                    schema.Get("allowedCallers") is "agentOnly" or "rendererOrAgent")
                .Select(function => function.Key).Distinct(StringComparer.Ordinal).ToArray()
            : [];
        if (allowed is not null || callables.Length > 0)
        {
            var rules = RuleBoundary().Split(grammar);
            var selected = new List<string>();
            AddRule(1, components);
            AddRule(2, creates);
            for (var index = 3; index <= 6; index++)
                AddRule(index, true);
            for (var index = 7; index <= 9; index++)
                AddRule(index, components);
            AddRule(10, data);
            AddRule(11, components);
            AddRule(12, AllowsMessage(allowed, "deleteSurface"));
            if (callables.Length > 0)
                selected.Add("To have the renderer run a function right away, output the call as a standalone command:\n" +
                    $"{callables[0]}(...)\nOnly these functions can be called this way: " +
                    string.Join(", ", callables.Select(name => $"`{name}`")) + ".");
            AddRule(13, components);
            AddRule(14, components);
            AddRule(15, components || data);
            if (!creates && (components || data))
                selected[^1] = selected[^1][..selected[^1].LastIndexOf('\n')];
            grammar = rules[0] + "\n\n" + string.Join("\n\n", selected.Select(IndentRule));

            void AddRule(int index, bool include)
            {
                if (!include)
                    return;
                var number = rules[index].IndexOf(' ') + 1;
                selected.Add(rules[index][number..].Replace("\n" + new string(' ', number), "\n", StringComparison.Ordinal));
            }
        }

        if (catalogs.Count > 1 && (components || data))
        {
            grammar += "\n\n## Multiple Catalogs\n\nEach component and function uses the catalog that defines it. " +
                "When several catalogs define the same name, use the `catalogId` keyword argument or a " +
                "`{catalogId: ...}` argument to a check. Leave catalog selection off the surface line.\n\n" +
                string.Join("\n", catalogs.Select(catalog => $"- `{catalog.CatalogId}`"));
        }
        return components ? grammar + Rules.Value[systemStart..] : grammar;

        static string IndentRule(string rule, int index)
        {
            var prefix = FormattableString.Invariant($"{index + 1}. ");
            return prefix + IndentLine().Replace(rule, "\n" + new string(' ', prefix.Length));
        }
    }

    private static string ReadRules()
    {
        using var stream = typeof(ExpressPrompt).Assembly.GetManifestResourceStream("A2UI.Agent.Upstream.ExpressRules.txt")!;
        using var reader = new StreamReader(stream);
        return reader.ReadToEnd().ReplaceLineEndings("\n").Trim();
    }

    private static SkillFile CatalogSkill(string id, string body, string examples, ISet<string>? occupied = null)
    {
        var parts = id.Split(['/', '\\'], StringSplitOptions.RemoveEmptyEntries)
            .Where(part => !part.EndsWith(".json", StringComparison.OrdinalIgnoreCase)).ToArray();
        var tail = parts.LastOrDefault() ?? "catalog";
        if (parts.Length > 1 && tail.StartsWith('v'))
            tail = parts[^2];
        var name = SkillName().Replace(tail.ToLowerInvariant(), "-").Trim('-');
        if (name.Length == 0)
            name = "catalog";
        var skillName = "a2ui-" + name;
        for (var i = 2; occupied?.Add(skillName + "/SKILL.md") == false; i++)
            skillName = FormattableString.Invariant($"a2ui-{name}-{i}");
        var description = $"UI component catalog signatures for {name}. Use when building {name} user interface components.";
        // Match the pinned skill front matter's 80-column YAML folding at a word boundary.
        var split = description.Length <= 67 ? -1 : description.IndexOf(' ', 68);
        if (split >= 0)
            description = description[..split] + "\n  " + description[(split + 1)..];
        return Skill(skillName, description, examples.Length == 0 ? body : body + "\n\n" + ExamplesHeading + examples);
    }

    private static SkillFile Skill(string name, string description, string body) =>
        new(name + "/SKILL.md", $"---\nname: {name}\ndescription: {description}\n---\n\n{body.Trim()}\n");

    [GeneratedRegex(@"\n\n(?=[0-9]+\. )", RegexOptions.CultureInvariant)]
    private static partial Regex RuleBoundary();

    [GeneratedRegex(@"\n(?!\n)", RegexOptions.CultureInvariant)]
    private static partial Regex IndentLine();

    [GeneratedRegex("[^a-z0-9-]+", RegexOptions.CultureInvariant)]
    private static partial Regex SkillName();
}
