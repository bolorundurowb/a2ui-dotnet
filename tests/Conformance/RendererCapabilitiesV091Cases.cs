using System.Text.Json;
using A2UI.Core;

internal static class RendererCapabilitiesV091Cases
{
    internal static void Run(JsonElement test)
    {
        var options = test.GetProperty("args");
        var error = RendererCapabilitiesV091.Create(test.GetProperty("catalogs").EnumerateArray(),
            options.GetProperty("includeInlineCatalogs").GetBoolean(), out var actual);
        CoreCases.Require(error is null, $"Could not generate legacy capabilities: {error}");
        CoreCases.Require(CoreCases.Equal(actual, test.GetProperty("expect")), $"Unexpected legacy capabilities: {actual}");
    }
}
