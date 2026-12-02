using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using A2UI.Agent.Builder.V10;
using A2UI.Core;

// Runs the upstream builder suite through the public typesafe builder entry points.
internal static class BuilderCases
{
    internal const string Path = "conformance/agent/builder/builder.yaml";

    internal static void Run(JsonElement test, string assets, bool legacy = false)
    {
        var actual = new JsonArray(FluentBuilderAst.RunCase(test, legacy).Select(message => (JsonNode)message.DeepClone()).ToArray());
        var goldenPath = System.IO.Path.Combine(assets, "conformance", "agent", "builder", "golden",
            test.GetProperty("golden").GetString()!);
        var expected = JsonNode.Parse(File.ReadAllText(goldenPath))!.AsArray();
        Require(Same(actual, expected), "Builder output differs from the golden document.");
        if (legacy)
            ValidateLegacy(actual, test);
        else
            Validate(actual, test);
    }

    private static void ValidateLegacy(JsonArray messages, JsonElement test)
    {
        var catalogue = LegacyCatalog.BasicV09;
        var catalogueId = catalogue.Definition.GetProperty("catalogId").GetString()!;
        var settings = test.TryGetProperty("validation", out var validation) ? validation : default;
        var relaxed = Flag(settings, "allow_missing_root") || Flag(settings, "allow_orphan_components") ||
            Flag(settings, "allow_dangling_references");
        var state = new LegacySurfaceState(new Dictionary<string, LegacyCatalog> { [catalogueId] = catalogue },
            validateCatalogue: true, validateGraph: !relaxed);
        var surface = test.GetProperty("surface_id").GetString()!;
        if (messages[0]?["createSurface"] is null)
        {
            var create = new JsonObject
            {
                ["version"] = "v0.9",
                ["createSurface"] = new JsonObject { ["surfaceId"] = surface, ["catalogId"] = catalogueId }
            };
            var error = state.Apply(Encoding.UTF8.GetBytes(create.ToJsonString()), out _);
            Require(error is null, error?.ToString() ?? "");
        }
        foreach (var message in messages)
        {
            var error = state.Apply(Encoding.UTF8.GetBytes(message!.ToJsonString()), out _);
            Require(error is null, error?.ToString() ?? "");
        }
    }

    private static void Validate(JsonArray messages, JsonElement test)
    {
        var validation = test.TryGetProperty("validation", out var settings) ? settings : default;
        using var session = new SurfaceSession(new CatalogRegistry(), new GraphValidationOptions
        {
            AllowMissingRoot = Flag(validation, "allow_missing_root"),
            AllowDanglingReferences = Flag(validation, "allow_dangling_references"),
            AllowOrphanComponents = Flag(validation, "allow_orphan_components") || Flag(validation, "allow_missing_root")
        });

        var created = messages.Select(message => message!["createSurface"]?["surfaceId"]?.GetValue<string>())
            .Where(id => id is not null).ToHashSet(StringComparer.Ordinal);
        var catalogId = test.TryGetProperty("catalog_id", out var catalog) ? catalog.GetString() : CatalogRegistry.BasicCatalogId;
        var envelopes = messages.Select(message => message!).ToList();
        foreach (var id in messages.Select(message => message!["updateComponents"]?["surfaceId"]?.GetValue<string>())
                     .Where(id => id is not null).Distinct(StringComparer.Ordinal))
        {
            if (!created.Contains(id))
            {
                envelopes.Insert(0, new JsonObject
                {
                    ["version"] = WireMessage.Version,
                    ["createSurface"] = new JsonObject { ["surfaceId"] = id, ["catalogId"] = catalogId }
                });
            }
        }

        foreach (var envelope in envelopes)
        {
            if (!WireMessage.TryDecode(Encoding.UTF8.GetBytes(envelope!.ToJsonString()), WireDirection.AgentToRenderer,
                    out var message, out var decodeError))
                throw new InvalidDataException(decodeError?.ToString() ?? "Decode failed.");
            if (session.Apply(message!) is { } problem)
                throw new InvalidDataException(problem.ToString());
        }
    }

    private static bool Flag(JsonElement value, string name) =>
        value.ValueKind == JsonValueKind.Object && value.TryGetProperty(name, out var property) && property.GetBoolean();

    private static bool Same(JsonNode? actual, JsonNode? expected) => (actual, expected) switch
    {
        (null, null) => true,
        (JsonObject left, JsonObject right) => left.Count == right.Count &&
            left.All(entry => right.TryGetPropertyValue(entry.Key, out var other) && Same(entry.Value, other)),
        (JsonArray left, JsonArray right) => left.Count == right.Count &&
            left.Zip(right).All(pair => Same(pair.First, pair.Second)),
        (JsonValue left, JsonValue right) when left.GetValueKind() == JsonValueKind.Number &&
            right.GetValueKind() == JsonValueKind.Number => left.GetValue<double>() == right.GetValue<double>(),
        (JsonValue left, JsonValue right) => JsonNode.DeepEquals(left, right),
        _ => false
    };

    private static void Require(bool condition, string description)
    {
        if (!condition)
            throw new InvalidDataException(description);
    }
}