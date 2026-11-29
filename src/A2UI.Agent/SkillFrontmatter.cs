namespace A2UI.Agent;

/// <summary>Formats agent skill Markdown front matter.</summary>
internal static class SkillFrontmatter
{
    private const int FoldWidth = 72;

    /// <summary>Builds the standard <c>---</c> block for a skill file.</summary>
    internal static string Block(string name, string description) =>
        $"---\nname: {name}\ndescription: {FormatDescription(description)}\n---\n\n";

    private static string FormatDescription(string description)
    {
        if (description.Length <= FoldWidth)
            return description;
        var index = description.LastIndexOf(' ', FoldWidth);
        if (index < 1)
            index = FoldWidth;
        return description[..index] + "\n  " + description[(index + 1)..];
    }
}