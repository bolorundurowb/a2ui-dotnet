using System.Text.Json;
using A2UI.Core;

internal static class CommonTypesV091Cases
{
    internal const string Path = "conformance/core/common_types.yaml";

    internal static void Run(JsonElement test, string assets)
    {
        if (test.GetProperty("action").ValueEquals("common_types_schema"))
        {
            using var expected = JsonDocument.Parse(File.ReadAllText(
                System.IO.Path.Combine(assets, test.GetProperty("expectFile").GetString()!)));
            CoreCases.Require(CoreCases.Equal(ProtocolSchemas.CommonTypesV091, expected.RootElement),
                "The common types schema differs from the pinned specification.");
            return;
        }

        var definition = test.GetProperty("definition").GetString()!;
        foreach (var step in test.GetProperty("steps").EnumerateArray())
        {
            var value = step.GetProperty("value");
            var error = ProtocolSchemas.ReadCommonTypeV091(definition, value, out var validated);
            if (step.TryGetProperty("expectError", out var expectedError))
            {
                CoreCases.Require(expectedError.GetProperty("category").ValueEquals(error?.Code),
                    $"Unexpected {definition} diagnostic for {value.GetRawText()}: {error}");
                continue;
            }

            CoreCases.Require(error is null, $"Unexpected {definition} error for {value.GetRawText()}: {error}");
            using var roundTrip = JsonDocument.Parse(JsonSerializer.Serialize(validated));
            CoreCases.Require(CoreCases.Equal(value, roundTrip.RootElement), "The validated value changed on round trip.");
        }
    }
}
