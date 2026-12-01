using System.Text;
using System.Text.Json;
using A2UI.Agent;

internal static class DirectJsonV091Checks
{
    internal static void Run(string assets)
    {
        var examples = Path.Combine(assets, "specification/v0_9_1/catalogs/basic/examples");
        foreach (var example in Directory.EnumerateFiles(examples, "*.json").Order(StringComparer.Ordinal))
        {
            using var input = JsonDocument.Parse(File.ReadAllText(example));
            var entries = input.RootElement.GetProperty("messages");
            var error = DirectJson.CompileV091(entries.GetRawText(), out var compiled);
            Require(error is null && compiled.Count == entries.GetArrayLength(),
                $"The pinned 0.9.1 example {Path.GetFileName(example)} was rejected: {error}");
        }

        var path = Path.Combine(examples, "scaffold-simple-text.json");
        using var fixture = JsonDocument.Parse(File.ReadAllText(path));
        var batch = fixture.RootElement.GetProperty("messages");
        foreach (var version in new[] { "v0.9", "v0.9.1" })
        {
            var raw = batch.GetRawText().Replace("\"v0.9\"", $"\"{version}\"", StringComparison.Ordinal);
            var error = DirectJson.CompileV091(raw, out var messages);
            Require(error is null, $"The pinned 0.9.1 example was rejected: {error}");
            Require(messages.Count == 2 && messages[1].GetProperty("version").GetString() == version &&
                messages[1].GetProperty("updateComponents").GetProperty("components")[0].GetProperty("id").GetString() == "root",
                "The renderer batch must retain operation order and wire version.");
        }

        var invalid = batch.GetRawText().Replace("\"Text\"", "\"UnknownComponent\"", StringComparison.Ordinal);
        Require(DirectJson.CompileV091(invalid, out var rejected) is not null && rejected.Count == 0,
            "An unknown component must reject the whole batch.");
        Require(DirectJson.CompileV091("""{"version":"v0.9.1","createSurface":{"surfaceId":"test"}}""", out _) is not null,
            "Legacy surface creation must declare its catalogue.");
        Require(DirectJson.CompileV091("""{"version":"v0.9.1","createSurface":{"surfaceId":"test","catalogId":"unknown"}}""", out _) is not null,
            "The Basic Catalogue compiler must reject an unsupported catalogue.");
        Require(DirectJson.CompileV091("""{"version":"1.0","deleteSurface":{"surfaceId":"test"}}""", out _) is not null,
            "The explicit legacy compiler must reject a 1.0 envelope.");

        var action = """
            {"version":"v0.9.1","action":{"name":"submit","surfaceId":"test","sourceComponentId":"root",
            "timestamp":"2026-12-01T09:00:00Z","context":{"name":"Ada"}}}
            """;
        var buffer = Encoding.UTF8.GetBytes(action);
        Require(DirectJson.ParseV091RendererMessage(buffer, out var parsed) is null,
            "A renderer action must be accepted.");
        buffer.AsSpan().Clear();
        Require(parsed.GetProperty("action").GetProperty("context").GetProperty("name").GetString() == "Ada",
            "The parsed renderer action must own its input.");
        Require(DirectJson.ParseV091RendererMessage(Encoding.UTF8.GetBytes(action.Replace("\"context\"", "\"other\"", StringComparison.Ordinal)), out _) is not null,
            "A renderer action must contain context.");

        Require(DirectJson.ParseV091RendererMessage(
            """{"version":"v0.9","error":{"code":"VALIDATION_FAILED","surfaceId":"test","path":"/text","message":"Expected text."}}"""u8.ToArray(),
            out var rendererError) is null && rendererError.GetProperty("error").GetProperty("path").ValueEquals("/text"),
            "A renderer validation error must preserve its path.");
        Require(DirectJson.ParseV091RendererMessage(
            """{"version":"v0.9.1","error":{"code":"VALIDATION_FAILED","surfaceId":"test","message":"Expected text."}}"""u8.ToArray(),
            out _) is not null, "A renderer validation error must include its path.");
    }

    private static void Require(bool condition, string message)
    {
        if (!condition)
            throw new InvalidDataException(message);
    }
}
