namespace A2UI.Agent;

/// <summary>Rendered inference-format instructions for a negotiated catalog set.</summary>
public interface IAgentPrompt
{
    /// <summary>The prompt snippet for the active catalogs.</summary>
    string Text { get; }

    /// <summary>Renders a monolithic Markdown skill whose body matches <see cref="Text"/>.</summary>
  /// <returns>Markdown with skill front matter and the generated instructions.</returns>
    string ToSkill();

    /// <summary>Creates the default monolithic skill export file for this prompt.</summary>
    /// <returns>The skill document and its default export path.</returns>
    SkillFile ToSkillFile();
}