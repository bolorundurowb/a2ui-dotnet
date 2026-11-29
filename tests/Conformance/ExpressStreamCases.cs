using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using A2UI.Agent;

internal static class ExpressStreamCases
{
    internal const string Path = "conformance/agent/express/response_streaming.yaml";

    internal static void Run(JsonElement test, string assets)
    {
        var args = test.GetProperty("args");
        var registry = AgentCases.RegisterCatalogs(args, assets);
        using var state = new RendererState(registry);
        var keys = args.TryGetProperty("progressive_keys", out var items) ? items.EnumerateArray().Select(i => i.GetString()!) : null;
        var wrapped = !args.TryGetProperty("wrapped", out var flag) || flag.GetBoolean();
        var stream = new ExpressStream(state, keys, wrapped, args.TryGetProperty("after_rejected_block", out _));
        var yielded = new List<StreamPart>();
        StreamCases.Steps(test, stream.Read, () => stream.InBlock, yielded);
        test.TryGetProperty("name", out var name);
        if (name.ValueKind == JsonValueKind.String &&
            name.ValueEquals("test_express_stream_update_surface_heals_reassigned_custom_id_without_dropping_baseline") &&
            (!state.TryGetSurface("s1", out var surface) ||
                !surface!.Components["hdr"].GetProperty("text").ValueEquals("Header") ||
                !surface.Components["body"].GetProperty("text").ValueEquals("Updated")))
            throw new InvalidDataException("The final explicit ID did not restore the provisional ID's baseline component.");
        if (name.ValueKind == JsonValueKind.String &&
            name.ValueEquals("test_express_stream_raw_string_ending_in_backslash_before_close_tag"))
        {
            using var splitState = new RendererState(registry);
            var split = new ExpressStream(splitState, []);
            var chunks = new List<StreamPart>();
            foreach (var character in test.GetProperty("steps")[0].GetProperty("input").GetString()!)
            {
                var diagnostic = split.Read(character.ToString(), out var part);
                if (diagnostic is not null)
                    throw new InvalidDataException(diagnostic.ToString());
                chunks.AddRange(part);
            }
            var finish = split.Read("", out var tail, true);
            chunks.AddRange(tail);
            if (finish is not null || !JsonNode.DeepEquals(Normalise(yielded), Normalise(chunks)))
                throw new InvalidDataException($"Single-character chunks changed the raw string case. {finish}");
        }
        if (!test.TryGetProperty("expect_matches_single_shot", out var match) || !match.GetBoolean())
            return;

        using var fresh = new RendererState(registry);
        var response = string.Concat(test.GetProperty("steps").EnumerateArray().Select(s => s.GetProperty("input").GetString()));
        var error = Express.ParseResponse(response, fresh, out var batch, out var turn, wrapped);
        using var candidate = turn;
        var expected = Normalise(batch.Select(part => new StreamPart(part.Text, part.Messages)));
        var actual = Normalise(yielded);
        if (error is not null || !JsonNode.DeepEquals(expected, actual))
            throw new InvalidDataException($"Single-shot and streamed parts differ. {error} Expected {expected}, got {actual}.");
    }

    private static JsonArray Normalise(IEnumerable<StreamPart> parts)
    {
        var result = new JsonArray();
        var text = new StringBuilder();
        foreach (var part in parts)
        {
            if (part.Text is { } value)
            {
                text.Append(value);
                continue;
            }
            FlushText();
            result.Add(JsonNode.Parse(DirectJson.Decompile(part.Messages!)));
        }
        FlushText();
        return result;

        void FlushText()
        {
            if (text.Length == 0)
                return;
            result.Add(text.ToString());
            text.Clear();
        }
    }
}
