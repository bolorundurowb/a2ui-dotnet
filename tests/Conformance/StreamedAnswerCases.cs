using System.Text.Json;
using A2UI.Agent;
using A2UI.Core;

internal static class StreamedAnswerCases
{
    internal const string Path = "conformance/agent/streamed_answer.yaml";

    internal static void Run(JsonElement test, string assets)
    {
        var args = test.GetProperty("args");
        var files = args.TryGetProperty("catalog", out var single)
            ? new[] { single.GetString()! }
            : FileNames(args.GetProperty("catalogs"));
        var catalogs = Load(files);
        var format = args.GetProperty("format").GetString() switch
        {
            "direct_json" => InferenceFormatKind.DirectJson,
            "express" => InferenceFormatKind.Express,
            var value => throw new InvalidDataException($"Unknown answer format '{value}'.")
        };
        if (RequestProcessor.Fixed(catalogs, out var processor, format: format) is { } problem)
            throw new InvalidDataException(problem.ToString());

        using var renderer = new RendererState(Load(args.TryGetProperty("renderer_catalogs", out var other)
            ? FileNames(other) : files));
        var diagnostic = processor!.OpenStreamedAnswer(renderer, out var answer);
        if (test.TryGetProperty("expect_error", out var error))
        {
            if (answer is not null || !error.GetProperty("category").ValueEquals(diagnostic?.Code))
                throw new InvalidDataException($"Unexpected open result: {diagnostic}.");
            return;
        }
        if (diagnostic is not null)
            throw new InvalidDataException(diagnostic.ToString());

        foreach (var step in test.GetProperty("steps").EnumerateArray())
        {
            Read(step.GetProperty("input").GetString()!);
            if (step.TryGetProperty("expect_in_block", out var block) && block.GetBoolean() != answer!.InBlock)
                throw new InvalidDataException("Incorrect block state.");
            Compare(step.GetProperty("expect_parts"));
        }
        Read("", final: true);
        if (test.TryGetProperty("expect_close", out var close))
            Compare(close);

        void Read(string chunk, bool final = false)
        {
            if (answer!.Read(chunk, final) is { } failure)
                throw new InvalidDataException(failure.ToString());
        }

        void Compare(JsonElement expected)
        {
            var parts = answer!.Parts;
            if (parts.Count != expected.GetArrayLength())
                throw new InvalidDataException($"Expected {expected.GetArrayLength()} answer parts, got {parts.Count}.");
            var index = 0;
            foreach (var item in expected.EnumerateArray())
            {
                var part = parts[index++];
                var matches = item.TryGetProperty("text", out var text) ? text.ValueEquals(part.Text)
                    : item.TryGetProperty("surface", out var surface) ? surface.ValueEquals(part.Surface?.Id) &&
                        renderer.TryGetSurface(part.Surface!.Id, out var current) && ReferenceEquals(part.Surface, current)
                    : item.GetProperty("error").GetProperty("category").ValueEquals(part.Error?.Code);
                if (!matches)
                    throw new InvalidDataException($"Answer part {index} differs from {item}.");
            }
        }

        CatalogRegistry Load(IEnumerable<string> names)
        {
            var registry = new CatalogRegistry(false);
            foreach (var file in names)
                if (!registry.TryRegister(File.ReadAllBytes(System.IO.Path.Combine(assets, "conformance", file)), out var failure))
                    throw new InvalidDataException(failure?.ToString());
            return registry;
        }

        static string[] FileNames(JsonElement list) => list.EnumerateArray().Select(item => item.GetString()!).ToArray();
    }
}
