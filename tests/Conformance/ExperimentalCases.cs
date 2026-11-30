using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using A2UI.Agent;
using A2UI.Agent.Experimental;
using A2UI.Core;

internal static class ExperimentalCases
{
    internal const string AtomPath = "conformance/agent/atom/compiler.yaml";
    internal const string ElementalPath = "conformance/agent/elemental/compiler.yaml";

    internal static void Run(JsonElement test, string assets)
    {
        var args = test.GetProperty("args");
        var registry = new CatalogRegistry(false);
        var file = Path.Combine(assets, "conformance", args.GetProperty("catalog").GetString()!);
        if (!registry.TryRegister(File.ReadAllBytes(file), out var catalogError))
            throw new InvalidDataException(catalogError?.ToString());
        var atom = args.GetProperty("format").GetString() switch
        {
            "atom" => true,
            "elemental" => false,
            var value => throw new InvalidDataException($"Unknown experimental format '{value}'.")
        };
        switch (test.GetProperty("action").GetString())
        {
            case "compile":
                var diagnostic = Compile(test.GetProperty("input").GetString()!, out var actual);
                if (test.TryGetProperty("expect_error", out var error))
                {
                    if (!error.GetProperty("category").ValueEquals(diagnostic?.Code) || actual.Count != 0)
                        throw new InvalidDataException($"Expected {error}, got {diagnostic}.");
                    return;
                }
                Check(diagnostic, actual, test.GetProperty("expect"));
                break;
            case "decompile":
                var expected = test.GetProperty("messages");
                var messages = expected.EnumerateArray().Select(Decode).ToArray();
                var notation = atom ? Atom.Decompile(messages, registry) : Elemental.Decompile(messages, registry);
                foreach (var literal in test.GetProperty("expect_contains").EnumerateArray())
                    if (!notation.Contains(literal.GetString()!, StringComparison.Ordinal))
                        throw new InvalidDataException($"Decompiled notation did not include {literal}.");
                if (test.GetProperty("expect_round_trip").GetBoolean())
                {
                    var roundTripError = Compile(notation, out var roundTrip);
                    Check(roundTripError, roundTrip, expected);
                }
                break;
            default:
                throw new InvalidDataException("Unknown experimental compiler action.");
        }

        A2uiDiagnostic? Compile(string source, out IReadOnlyList<WireMessage> output) =>
            atom ? Atom.Compile(source, registry, out output) : Elemental.Compile(source, registry, out output);
    }

    private static WireMessage Decode(JsonElement json)
    {
        if (!WireMessage.TryDecode(Encoding.UTF8.GetBytes(json.GetRawText()), WireDirection.AgentToRenderer,
                out var message, out var diagnostic))
            throw new InvalidDataException(diagnostic?.ToString());
        return message!;
    }

    private static void Check(A2uiDiagnostic? diagnostic, IReadOnlyList<WireMessage> actual, JsonElement expected)
    {
        if (diagnostic is not null)
            throw new InvalidDataException(diagnostic.ToString());
        var json = DirectJson.Decompile(actual);
        if (!JsonNode.DeepEquals(JsonNode.Parse(json), JsonNode.Parse(expected.GetRawText())))
            throw new InvalidDataException($"Unexpected messages: {json}");
    }
}
