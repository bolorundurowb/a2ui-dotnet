using System.Diagnostics;
using System.Text.Json;
using A2UI.Agent;
using A2UI.Core;

internal static class AgentScaling
{
    internal static string RunLegacy(JsonElement test, string assets)
    {
        var args = test.GetProperty("args");
        var path = Path.Combine(assets, "conformance", args.GetProperty("catalog").GetString()!);
        if (!LegacyCatalog.TryLoad(File.ReadAllBytes(path), out var catalogue, out var load))
            throw new InvalidDataException(load?.ToString());
        var id = catalogue!.Definition.GetProperty("catalogId").GetString()!;
        var catalogs = new Dictionary<string, LegacyCatalog> { [id] = catalogue };
        var keys = args.GetProperty("progressive_keys").EnumerateArray().Select(key => key.GetString()!).ToArray();
        var chunkSize = test.GetProperty("chunk_size").GetInt32();
        var sizes = test.GetProperty("sizes");
        var first = Prepare(sizes[0].GetInt32());
        var second = Prepare(sizes[1].GetInt32());
        Measure(first);
        Measure(second);
        var smaller = new double[5];
        var larger = new double[5];
        for (var i = 0; i < smaller.Length; i++)
        {
            smaller[i] = Measure(first);
            larger[i] = Measure(second);
        }
        Array.Sort(smaller);
        Array.Sort(larger);
        var ratio = larger[2] / smaller[2];
        var limit = test.GetProperty("max_ratio").GetDouble();
        var summary = $"Medians {smaller[2]:F2} and {larger[2]:F2} ms, ratio {ratio:F2}, limit {limit}.";
        if (ratio > limit)
            throw new InvalidDataException(summary);
        return summary;

        (string[] Chunks, byte[] Create) Prepare(int count)
        {
            var messages = CoreScaling.Expand(test.GetProperty("payload"), count);
            var surface = messages[0].GetProperty("updateComponents").GetProperty("surfaceId").GetString()!;
            var create = System.Text.Json.JsonSerializer.SerializeToUtf8Bytes(new
            {
                version = messages[0].GetProperty("version").GetString(),
                createSurface = new { surfaceId = surface, catalogId = id }
            });
            var response = "<a2ui-json>" + messages.GetRawText() + "</a2ui-json>";
            return (Enumerable.Range(0, (response.Length + chunkSize - 1) / chunkSize)
                .Select(i => response.Substring(i * chunkSize, Math.Min(chunkSize, response.Length - i * chunkSize))).ToArray(), create);
        }

        double Measure((string[] Chunks, byte[] Create) fixture)
        {
            var start = Stopwatch.GetTimestamp();
            var state = new LegacySurfaceState(catalogs);
            if (state.Apply(fixture.Create, out _) is { } creation)
                throw new InvalidDataException(creation.ToString());
            var parser = new LegacyDirectJsonStream(state, keys);
            for (var i = 0; i < fixture.Chunks.Length - 1; i++)
                if (parser.Read(fixture.Chunks[i], out _) is { } error)
                    throw new InvalidDataException(error.ToString());
            var close = parser.Read(fixture.Chunks[^1], out _);
            // The upstream harness allows the final tree check to reject a surface
            // whose root existed before the measured response.
            if (close is not { Code: "ValidationError", Message: "Missing root component." })
                throw new InvalidDataException($"Expected only the final missing-root diagnostic, got {close}.");
            return Stopwatch.GetElapsedTime(start).TotalMilliseconds;
        }
    }

    internal static string Run(JsonElement test, string assets)
    {
        var registry = new CatalogRegistry(false);
        var args = test.GetProperty("args");
        if (!registry.TryRegister(File.ReadAllBytes(Path.Combine(assets, "conformance", args.GetProperty("catalog").GetString()!)), out var diagnostic))
            throw new InvalidDataException(diagnostic?.ToString());
        var keys = args.TryGetProperty("progressive_keys", out var keyList)
            ? keyList.EnumerateArray().Select(k => k.GetString()!).ToArray() : [];
        var express = args.TryGetProperty("format", out var format) && format.ValueEquals("express");
        var overhead = test.TryGetProperty("size", out var size);
        var small = Payload(overhead ? size.GetInt32() : test.GetProperty("sizes")[0].GetInt32());
        var large = overhead ? small : Payload(test.GetProperty("sizes")[1].GetInt32());
        var streaming = test.GetProperty("operation").ValueEquals("parse_chunk");
        var chunk = test.TryGetProperty("chunk_size", out var count) ? count.GetInt32() : 16;
        Measure(small, !overhead && streaming);
        Measure(large, streaming);
        var first = new double[5];
        var second = new double[5];
        for (var i = 0; i < 5; i++)
        {
            first[i] = Measure(small, !overhead && streaming);
            second[i] = Measure(large, streaming);
        }
        Array.Sort(first);
        Array.Sort(second);
        var ratio = second[2] / first[2];
        var limit = test.GetProperty("max_ratio").GetDouble();
        var summary = $"Medians {first[2]:F2} and {second[2]:F2} ms, ratio {ratio:F2}, limit {limit}.";
        if (ratio > limit) throw new InvalidDataException(summary);
        return summary;

        string Payload(int length) => express
            ? CoreScaling.ExpandText(test.GetProperty("payload"), length)
            : CoreScaling.Expand(test.GetProperty("payload"), length).GetRawText();

        double Measure(string payload, bool stream)
        {
            var wrapped = "<a2ui-json>" + payload + "</a2ui-json>";
            var start = Stopwatch.GetTimestamp();
            if (stream)
            {
                using var state = new RendererState(registry);
                var parser = new DirectJsonStream(state, keys);
                for (var i = 0; i < wrapped.Length; i += chunk)
                    if (parser.Read(wrapped.Substring(i, Math.Min(chunk, wrapped.Length - i)), out _) is { } error)
                        throw new InvalidDataException(error.ToString());
                if (parser.Read("", out _, true) is { } end) throw new InvalidDataException(end.ToString());
            }
            else if ((express ? Express.Compile(payload, registry, out _) : DirectJson.Compile(payload, registry, out _)) is { } error)
                throw new InvalidDataException(error.ToString());
            return Stopwatch.GetElapsedTime(start).TotalMilliseconds;
        }
    }
}
