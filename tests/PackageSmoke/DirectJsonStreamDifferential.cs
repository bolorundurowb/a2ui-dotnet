using System.Text;
using A2UI.Agent;
using A2UI.Agent.Testing;
using A2UI.Core;

internal static class DirectJsonStreamDifferential
{
    private const int Seed = 0x4A7B_0073;

    internal static void Run()
    {
        foreach (var payload in SamplePayloads())
            CompareAllChunkings(payload);
        CompareRetainedComponentPreviews();
        CompareDataPreviews();
    }

    private static IEnumerable<string> SamplePayloads()
    {
        yield return """[{"version":"1.0","createSurface":{"surfaceId":"s"}}]""";
        yield return """
            [{"version":"1.0","createSurface":{"surfaceId":"s","components":[{"id":"root","component":"Text","text":"Hello"}]}},
             {"version":"1.0","updateDataModel":{"surfaceId":"s","value":{"title":"₦100"}}}]
            """;
        yield return BuildGenerated(6);
        yield return """
            [{"version":"1.0","createSurface":{"surfaceId":"s"}},
             {"version":"1.0","updateDataModel":{"surfaceId":"s","path":"/items","value":[{"name":"one","count":1}, ["two",2], null, true, -1.5e2, "₦100"]}},
             {"version":"1.0","updateDataModel":{"surfaceId":"s","path":"/last","value":"done"}}]
            """;
    }

    private static string BuildGenerated(int count)
    {
        var builder = new StringBuilder("[");
        for (var i = 0; i < count; i++)
        {
            if (i > 0) builder.Append(',');
            builder.Append("{\"version\":\"1.0\",\"createSurface\":{\"surfaceId\":\"s");
            builder.Append(i);
            builder.Append("\"}}");
        }

        builder.Append(']');
        return builder.ToString();
    }

    private static void CompareAllChunkings(string payload)
    {
        var wrapped = "<a2ui-json>" + payload + "</a2ui-json>";
        var rng = new Random(Seed ^ payload.Length);
        for (var attempt = 0; attempt < 64; attempt++)
        {
            var split = 1 + rng.Next(128);
            var sizes = Chunks(wrapped, split, attempt);
            if (!ReferenceFeedsSuccessfully(wrapped, sizes))
                continue;
            AssertSame(wrapped, sizes);
        }
    }

    private static bool ReferenceFeedsSuccessfully(string wrapped, IReadOnlyList<int> sizes)
    {
        using var state = new RendererState(new CatalogRegistry());
        var stream = new DirectJsonStreamReference(state);
        var offset = 0;
        try
        {
            foreach (var size in sizes)
            {
                if (stream.Read(wrapped.Substring(offset, size), out _) is not null)
                    return false;
                offset += size;
            }

            return stream.Read("", out _, final: true) is null;
        }
        catch (InvalidOperationException)
        {
            return false;
        }
    }

    private static IReadOnlyList<int> Chunks(string value, int maxSize, int attempt)
    {
        var rng = new Random(Seed ^ (value.Length * 31) ^ maxSize ^ attempt);
        var sizes = new List<int>();
        var offset = 0;
        while (offset < value.Length)
        {
            var next = Math.Min(maxSize, Math.Max(1, 1 + rng.Next(maxSize)));
            next = Math.Min(next, value.Length - offset);
            sizes.Add(next);
            offset += next;
        }

        return sizes;
    }

    private static void AssertSame(string wrapped, IReadOnlyList<int> chunkSizes)
    {
        using var referenceState = new RendererState(new CatalogRegistry());
        using var candidateState = new RendererState(new CatalogRegistry());
        var reference = new DirectJsonStreamReference(referenceState);
        var candidate = new DirectJsonStream(candidateState);
        var offset = 0;
        foreach (var size in chunkSizes)
        {
            var chunk = wrapped.Substring(offset, size);
            offset += size;
            var referenceEnded = false;
            var candidateEnded = false;
            A2uiDiagnostic? referenceError = null;
            A2uiDiagnostic? candidateError = null;
            IReadOnlyList<StreamPart> referenceParts = [];
            IReadOnlyList<StreamPart> candidateParts = [];
            try
            {
                referenceError = reference.Read(chunk, out referenceParts);
            }
            catch (InvalidOperationException)
            {
                referenceEnded = true;
            }

            try
            {
                candidateError = candidate.Read(chunk, out candidateParts);
            }
            catch (InvalidOperationException)
            {
                candidateEnded = true;
            }

            if (referenceEnded != candidateEnded)
                throw new InvalidOperationException("Reference and candidate completion diverged mid-stream.");
            if (referenceEnded)
            {
                if (offset < wrapped.Length)
                    throw new InvalidOperationException("The stream ended before the chunk plan finished.");
                break;
            }

            if (!SameDiagnostic(referenceError, candidateError) || !SameParts(referenceParts, candidateParts))
                throw new InvalidOperationException("Reference and candidate diverged mid-stream.");
        }

        if (offset != wrapped.Length)
            throw new InvalidOperationException("Chunk plan did not cover the full response.");

        if (reference.InBlock || candidate.InBlock)
        {
            var referenceEnd = reference.Read("", out var referenceTail, final: true);
            var candidateEnd = candidate.Read("", out var candidateTail, final: true);
            if (!SameDiagnostic(referenceEnd, candidateEnd) || !SameParts(referenceTail, candidateTail))
                throw new InvalidOperationException("Reference and candidate diverged at the end of the stream.");
        }
    }

    private static bool SameDiagnostic(A2uiDiagnostic? left, A2uiDiagnostic? right) =>
        left?.Code == right?.Code && left?.Message == right?.Message;

    private static void CompareRetainedComponentPreviews()
    {
        string[] chunks =
        [
            """<a2ui-json>[{"version":"1.0","createSurface":{"surfaceId":"pré\ns","catalogId":"https://a2ui.org/specification/v1_0/catalogs/basic/catalog.json"}}""",
            """, {"version":"1.0","updateComponents":{"surfaceId":"pré\ns","components":[""",
            """{"id":"root","component":"Column","children":["one","two"]}""",
            """, {"id":"one","component":"Text","text":"₦100"}""",
            """, {"id":"two","component":"Text","text":"</a2ui-json>"}""",
            """,]}}]</a2ui-json>"""
        ];
        using var referenceState = new RendererState(new CatalogRegistry());
        using var candidateState = new RendererState(new CatalogRegistry());
        var reference = new DirectJsonStreamReference(referenceState);
        var candidate = new DirectJsonStream(candidateState);
        var parts = new List<(IReadOnlyList<StreamPart> Expected, IReadOnlyList<StreamPart> Actual)>();
        foreach (var chunk in chunks)
        {
            var referenceError = reference.Read(chunk, out var expected);
            var candidateError = candidate.Read(chunk, out var actual);
            if (referenceError is not null || candidateError is not null)
                throw new InvalidOperationException($"Component preview failed: {referenceError ?? candidateError}");
            parts.Add((expected, actual));
        }
        if (parts[2].Expected.Count == 0 || parts[3].Expected.Count == 0 || parts[4].Expected.Count == 0)
            throw new InvalidOperationException("The reference did not produce the expected cumulative previews.");
        foreach (var (expected, actual) in parts)
        {
            if (!SameParts(expected, actual))
                throw new InvalidOperationException("A retained cumulative component preview diverged from the reference.");
            var encodedExpected = expected.Where(part => part.Messages is not null).Select(part => DirectJson.Decompile(part.Messages!));
            var encodedActual = actual.Where(part => part.Messages is not null).Select(part => DirectJson.Decompile(part.Messages!));
            if (!encodedExpected.SequenceEqual(encodedActual))
                throw new InvalidOperationException("An encoded cumulative component preview diverged from the reference.");
        }
    }

    private static void CompareDataPreviews()
    {
        string[] chunks =
        [
            """<a2ui-json>[{"version":"1.0","createSurface":{"surfaceId":"s"}}""",
            """, {"version":"1.0","updateDataModel":{"surfaceId":"s","path":"/items","value":[""",
            """{"name":"₦1""",
            """00","count":1""",
            """2}, {"name":"B""",
            "ee\"}, [null, true], \"end\"",
            """,]}}, {"version":"1.0","updateDataModel":{"surfaceId":"s","path":"/other","value":3}}]</a2ui-json>"""
        ];
        using var referenceState = new RendererState(new CatalogRegistry());
        using var candidateState = new RendererState(new CatalogRegistry());
        var reference = new DirectJsonStreamReference(referenceState, ["name"]);
        var candidate = new DirectJsonStream(candidateState, ["name"]);
        var parts = new List<(IReadOnlyList<StreamPart> Expected, IReadOnlyList<StreamPart> Actual)>();
        for (var index = 0; index < chunks.Length; index++)
        {
            var referenceError = reference.Read(chunks[index], out var expected);
            var candidateError = candidate.Read(chunks[index], out var actual);
            if (referenceError is not null || candidateError is not null)
                throw new InvalidOperationException($"Data preview failed: {referenceError ?? candidateError}");
            parts.Add((expected, actual));
            if (index is 2 or 4 or 6)
            {
                referenceState.TryGetSurface("s", out var referenceSnapshot);
                candidateState.TryGetSurface("s", out var candidateSnapshot);
                if (referenceSnapshot!.DataModel.GetRawText() != candidateSnapshot!.DataModel.GetRawText())
                    throw new InvalidOperationException("An observed data preview diverged from the reference.");
            }
            if (index == 3)
            {
                ApplyUnrelatedUpdate(referenceState);
                ApplyUnrelatedUpdate(candidateState);
            }
        }
        foreach (var (expected, actual) in parts)
            if (!SameParts(expected, actual))
                throw new InvalidOperationException("A retained cumulative data preview diverged from the reference.");

        static void ApplyUnrelatedUpdate(RendererState state)
        {
            var json = """{"version":"1.0","updateDataModel":{"surfaceId":"s","path":"/unrelated","value":true}}"""u8;
            if (!WireMessage.TryDecode(json.ToArray(), WireDirection.AgentToRenderer, out var message, out var decodeError))
                throw new InvalidOperationException($"Invalid independent update: {decodeError}");
            if (state.Prepare([message!], out var turn) is { } prepareError)
                throw new InvalidOperationException($"Independent update failed: {prepareError}");
            using (turn)
            {
                turn!.Commit();
                turn.Acknowledge(message!);
            }
        }
    }

    private static bool SameParts(IReadOnlyList<StreamPart> left, IReadOnlyList<StreamPart> right)
    {
        if (left.Count != right.Count) return false;
        for (var i = 0; i < left.Count; i++)
        {
            if (left[i].Text != right[i].Text) return false;
            if (left[i].Error?.Code != right[i].Error?.Code) return false;
            var leftMessages = left[i].Messages ?? [];
            var rightMessages = right[i].Messages ?? [];
            if (leftMessages.Count != rightMessages.Count) return false;
            for (var m = 0; m < leftMessages.Count; m++)
                if (leftMessages[m].Envelope.GetRawText() != rightMessages[m].Envelope.GetRawText())
                    return false;
        }

        return true;
    }
}
