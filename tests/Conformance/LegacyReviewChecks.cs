using System.Text;
using System.Text.Json;
using A2UI.Agent;
using A2UI.Core;

internal static class LegacyReviewChecks
{
    internal static int Run()
    {
        var failures = 0;
        foreach (var (name, check) in new (string, Action)[]
        {
            ("Merged components satisfy catalogue constraints", MergedComponents),
            ("Node projection rejection leaves the previous snapshot", NodeProjection),
            ("Negotiated inline components can be validated", InlineComponents),
            ("Negotiated inline functions can be validated", InlineFunctions),
            ("A peer can replay deferred data updates", ReplayDeferredData)
        })
        {
            try
            {
                check();
                Console.WriteLine($"PASS {name}");
            }
            catch (Exception error)
            {
                failures++;
                Console.Error.WriteLine($"FAIL {name}: {error.Message}");
            }
        }
        return failures == 0 ? 0 : 1;
    }

    private static void MergedComponents()
    {
        const string definition = """
            {"catalogId":"test","components":{"Thing":{"type":"object","properties":{"a":{"type":"string"},"b":{"type":"string"}},"not":{"required":["a","b"]}}}}
            """;
        CoreCases.Require(LegacyCatalog.TryLoad(Bytes(definition), out var catalog, out var error), $"Load failed: {error}");
        var state = State(catalog!);
        Apply(state, Create);
        Apply(state, """
            {"version":"v0.9","updateComponents":{"surfaceId":"s","components":[{"id":"root","component":"Thing","a":"one"}]}}
            """);
        state.TryGetSurface("s", out var before, out _);
        var rejection = state.Apply(Bytes("""
            {"version":"v0.9","updateComponents":{"surfaceId":"s","components":[{"id":"root","component":"Thing","b":"two"}]}}
            """), out _);
        state.TryGetSurface("s", out var after, out _);
        CoreCases.Require(rejection is { Code: "ValidationError" } && ReferenceEquals(before, after),
            "The update must reject an invalid merge and preserve the committed snapshot.");
    }

    private static void NodeProjection()
    {
        var state = State(LegacyCatalog.BasicV09);
        Apply(state, Create);
        using var tracker = new LegacyNodeTracker(state, "s");
        state.TryGetSurface("s", out var before, out _);
        var rejection = state.Apply(Bytes("""
            {"version":"v0.9","updateComponents":{"surfaceId":"s","components":[{"id":"root","component":"Card","child":"root"}]}}
            """), out _);
        state.TryGetSurface("s", out var after, out _);
        CoreCases.Require(rejection is not null && ReferenceEquals(before, after) && tracker.Nodes.Count == 0,
            "An unmountable update must return a diagnostic and preserve state and mounted nodes.");
    }

    private static void InlineComponents()
    {
        var catalog = Negotiate("""
            {"components":{"Badge":{"type":"object","properties":{"component":{"const":"Badge"},"label":{"type":"string"}},"required":["component","label"]}}}
            """);
        var error = catalog.ValidateComponent(Json("""{"id":"root","component":"Badge","label":"Ready"}"""));
        CoreCases.Require(error is null, $"The negotiated Badge was rejected: {error}");
        CoreCases.Require(catalog.ValidateComponent(Json("""{"id":"root","component":"Badge"}""")) is not null,
            "The negotiated Badge must still require its label.");
    }

    private static void InlineFunctions()
    {
        var catalog = Negotiate("""
            {"functions":[{"name":"formatBadge","returnType":"string","parameters":{"type":"object","properties":{"label":{"type":"string"}},"required":["label"]}}]}
            """);
        var error = catalog.ValidateComponent(Json("""
            {"id":"root","component":"Text","text":{"call":"formatBadge","args":{"label":"Ready"},"returnType":"string"}}
            """));
        CoreCases.Require(error is null, $"The negotiated function was rejected: {error}");
        CoreCases.Require(catalog.ValidateComponent(Json("""
            {"id":"root","component":"Text","text":{"call":"formatBadge","args":{},"returnType":"string"}}
            """)) is not null, "The negotiated function must still require its label argument.");
    }

    private static LegacyCatalog Negotiate(string addition)
    {
        var basic = LegacyCatalog.BasicV09.Definition;
        var entry = System.Text.Json.Nodes.JsonNode.Parse(addition)!;
        entry["catalogId"] = basic.GetProperty("catalogId").GetString();
        var capabilities = JsonSerializer.SerializeToElement(new
        {
            supportedCatalogIds = new[] { basic.GetProperty("catalogId").GetString() },
            inlineCatalogs = new[] { entry }
        });
        CoreCases.Require(CatalogNegotiation.TrySelectV091Catalog([basic], capabilities, true, out var merged, out var error),
            $"Negotiation failed: {error}");
        CoreCases.Require(LegacyCatalog.TryLoad(Bytes(merged.GetRawText()), out var catalog, out var load),
            $"The negotiated catalogue could not be loaded: {load}");
        return catalog!;
    }

    private static void ReplayDeferredData()
    {
        var mirror = State(LegacyCatalog.BasicV09);
        var peer = State(LegacyCatalog.BasicV09);
        var stream = new LegacyDirectJsonStream(mirror) { AllowEarlySurfaceUpdates = true };
        Feed("""
            <a2ui-json>[{"version":"v0.9","updateDataModel":{"surfaceId":"s","value":{"name":"Ada"}}},
            """, final: false);
        Feed(Create + "]</a2ui-json>", final: true);
        CoreCases.Require(peer.TryGetSurface("s", out var surface, out _) &&
            surface!.TryGetData("/name", out var value) && value.ValueEquals("Ada"),
            "The receiving surface never obtained the deferred data.");

        void Feed(string input, bool final)
        {
            var error = stream.Read(input, out var parts, final);
            CoreCases.Require(error is null, $"Stream rejected the input: {error}");
            foreach (var part in parts)
                if (part.Messages is { } messages)
                    foreach (var message in messages)
                        Apply(peer, message.GetRawText());
        }
    }

    private const string Create = """{"version":"v0.9","createSurface":{"surfaceId":"s","catalogId":"test"}}""";
    private static LegacySurfaceState State(LegacyCatalog catalog) => new(new Dictionary<string, LegacyCatalog> { ["test"] = catalog });
    private static byte[] Bytes(string text) => Encoding.UTF8.GetBytes(text);
    private static JsonElement Json(string text)
    {
        using var document = JsonDocument.Parse(text);
        return document.RootElement.Clone();
    }

    private static void Apply(LegacySurfaceState state, string text)
    {
        var error = state.Apply(Bytes(text), out _);
        CoreCases.Require(error is null, $"An emitted envelope could not be applied: {error}");
    }
}
