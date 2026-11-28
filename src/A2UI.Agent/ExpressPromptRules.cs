using System.Text.RegularExpressions;

namespace A2UI.Agent;

/// <summary>Express DSL contract text and allowlist filtering.</summary>
internal static partial class ExpressPromptRules
{
    private const string RootExampleLine = "root = ComponentA(...)";

    private static readonly Lazy<string> RulesV10 = new(() => ReadEmbedded("A2UI.Agent.Upstream.ExpressRulesV10.txt"));
    private static readonly Lazy<string> RulesV09 = new(() => ReadEmbedded("A2UI.Agent.Upstream.ExpressRulesV09.txt"));

    internal static string BuildBaseRules(
        bool v10,
        IReadOnlyList<string>? allowedMessages,
        IReadOnlyList<string> agentCallableFunctions,
        string? rootComponentName,
        int catalogCount)
    {
        var source = (v10 ? RulesV10.Value : RulesV09.Value).ReplaceLineEndings("\n");
        var baseRules = allowedMessages is null && agentCallableFunctions.Count == 0
            ? source
            : FilterRules(source, allowedMessages, agentCallableFunctions);
        if (rootComponentName is not null)
            baseRules = baseRules.Replace(RootExampleLine, $"root = {rootComponentName}(...)", StringComparison.Ordinal);
        return baseRules;
    }

    private static string ReadEmbedded(string name)
    {
        using var stream = typeof(ExpressPromptRules).Assembly.GetManifestResourceStream(name)!;
        using var reader = new StreamReader(stream);
        return reader.ReadToEnd();
    }

    private static string FilterRules(string source, IReadOnlyList<string>? allowed, IReadOnlyList<string> callable)
    {
        var allowedSet = allowed?.ToHashSet(StringComparer.Ordinal);
        bool allows(params string[] names) => allowedSet is null || names.Any(allowedSet.Contains);

        var creates = allows("createSurface", "CreateSurfaceMessage");
        var components = creates || allows("updateComponents", "UpdateComponentsMessage");
        var data = allows("updateDataModel", "UpdateDataModelMessage");
        var delete = allows("deleteSurface", "DeleteSurfaceMessage");
        var callRenderer = allows("callRendererFunction", "CallRendererFunctionMessage") && callable.Count > 0;

        var contractEnd = source.IndexOf("## Grammar Rules\n\n", StringComparison.Ordinal);
        if (contractEnd < 0)
            return source;
        var contract = source[..contractEnd];
        var rulesBlock = source[(contractEnd + "## Grammar Rules\n\n".Length)..];
        var rawRules = RuleSplitRegex().Split(rulesBlock.Trim());
        var bodies = rawRules.Select(StripRulePrefix).ToList();
        if (bodies.Count < 15)
            return source;

        var selected = new List<string>();
        if (components)
            selected.Add(bodies[0]);
        if (creates)
            selected.Add(bodies[1]);
        selected.AddRange(bodies[2..6]);
        if (components)
            selected.AddRange(bodies[6..9]);
        if (data)
            selected.Add(bodies[9]);
        if (components)
            selected.Add(bodies[10]);
        if (delete)
            selected.Add(bodies[11]);
        if (callRenderer)
            selected.Add(RendererCallRule(callable));
        if (components)
            selected.AddRange(bodies[12..14]);
        if (components || data)
        {
            var surfaceRule = bodies[14];
            if (!creates)
                surfaceRule = string.Join('\n', surfaceRule.Split('\n')[..^1]);
            selected.Add(surfaceRule);
        }

        var output = new List<string> { contract + "## Grammar Rules" };
        for (var i = 0; i < selected.Count; i++)
        {
            var prefix = $"{i + 1}. ";
            var body = RuleBodyRegex().Replace(selected[i], m => "\n" + new string(' ', prefix.Length));
            output.Add(prefix + body);
        }

        return string.Join("\n\n", output);
    }

    private static string StripRulePrefix(string rule)
    {
        var match = RulePrefixRegex().Match(rule);
        return match.Success ? RuleBodyRegex().Replace(rule[match.Length..], "\n") : rule;
    }

    private static string RendererCallRule(IReadOnlyList<string> names)
    {
        var formatted = string.Join(", ", names.Select(n => $"`{n}`"));
        return
            "To have the renderer run a function right away, output the call as a standalone command (no variable assignment):\n"
            + $"{names[0]}(...)\nOnly these functions can be called this way: {formatted}.";
    }

    [GeneratedRegex(@"\n\n(?=\d+\. )")]
    private static partial Regex RuleSplitRegex();

    [GeneratedRegex(@"^\d+\. ")]
    private static partial Regex RulePrefixRegex();

    [GeneratedRegex(@"\n(?!\n)")]
    private static partial Regex RuleBodyRegex();
}