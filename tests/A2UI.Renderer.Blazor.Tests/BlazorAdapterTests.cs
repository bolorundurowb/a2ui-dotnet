using System.Text;
using System.Text.Json;
using A2UI.Core;
using A2UI.Renderer.Blazor;
using A2UI.Renderer.Blazor.Basic;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;

namespace A2UI.Renderer.Blazor.Tests;

public static class BlazorAdapterTests
{
    internal static async Task<int> RunAsync()
    {
        var failures = 0;
        failures += await TestTextRenders();
        failures += await TestAccessibilityAttributes();
        failures += await TestBindingWriteBack();
        failures += await TestActionDispatch();
        failures += await TestUserActivation();
        failures += await TestCleanupReleasesSubscriptions();
        return failures;
    }

    private static async Task<int> TestTextRenders()
    {
        using var session = CreateSession(out var catalogs);
        Apply(session, new
        {
            version = "1.0",
            createSurface = new
            {
                surfaceId = "s",
                catalogId = CatalogRegistry.BasicCatalogId,
                components = new[]
                {
                    new { id = "root", component = "Text", text = "₦4,843 deposit" }
                }
            }
        });

        using (var probe = new A2uiRendererState(session, catalogs, "s"))
        {
            if (probe.GetRootNode() is null)
                return Fail("NodeResolver did not mount the root component.");
        }

        var html = await RenderSurface(session, catalogs, "s");
        return html.Contains("4,843 deposit", StringComparison.Ordinal) &&
               (html.Contains("₦4,843", StringComparison.Ordinal) || html.Contains("&#x20A6;4,843", StringComparison.Ordinal))
            ? 0
            : Fail($"Text content missing from HTML. Output: {html}");
    }

    private static async Task<int> TestAccessibilityAttributes()
    {
        using var session = CreateSession(out var catalogs);
        ApplyJson(session, """
            {"version":"1.0","createSurface":{
              "surfaceId":"s","catalogId":"https://a2ui.org/specification/v1_0/catalogs/basic/catalog.json",
              "components":[
                {"id":"root","component":"Button","child":"label",
                 "action":{"event":{"name":"tap"}},
                 "@accessibility":{"label":"Pay in NGN","description":"Charges the default wallet","live":"polite"}},
                {"id":"label","component":"Text","text":"Pay"}]}}
            """);

        var html = await RenderSurface(session, catalogs, "s");
        if (!html.Contains("aria-label=\"Pay in NGN\"", StringComparison.Ordinal))
            return Fail("aria-label missing.");
        if (!html.Contains("aria-description=\"Charges the default wallet\"", StringComparison.Ordinal))
            return Fail("aria-description missing.");
        if (!html.Contains("aria-live=\"polite\"", StringComparison.Ordinal))
            return Fail("aria-live missing.");
        return 0;
    }

    private static async Task<int> TestBindingWriteBack()
    {
        using var session = CreateSession(out var catalogs);
        Apply(session, new
        {
            version = "1.0",
            createSurface = new
            {
                surfaceId = "s",
                catalogId = CatalogRegistry.BasicCatalogId,
                dataModel = new { amount = "₦1,000" },
                components = new object[]
                {
                    new Dictionary<string, object>
                    {
                        ["id"] = "root",
                        ["component"] = "TextField",
                        ["label"] = "Amount",
                        ["value"] = new Dictionary<string, object> { ["@path"] = "/amount" }
                    }
                }
            }
        });

        using var state = new A2uiRendererState(session, catalogs, "s");
        var root = state.GetRootNode();
        if (root is null)
            return Fail("Root node missing.");

        var written = state.Resolver.Write(root, "value", JsonSerializer.SerializeToElement("₦2,000"));
        if (written is not null)
            return Fail($"Write failed: {written.Message}");

        if (!session.TryGetSurface("s", out var snapshot) || snapshot is null ||
            !snapshot.TryGetData("/amount", out var amount) || amount.GetString() != "₦2,000")
            return Fail("Data model did not update.");
        return 0;
    }

    private static async Task<int> TestActionDispatch()
    {
        using var session = CreateSession(out var catalogs);
        Apply(session, new
        {
            version = "1.0",
            createSurface = new
            {
                surfaceId = "s",
                catalogId = CatalogRegistry.BasicCatalogId,
                dataModel = new { currency = "NGN" },
                components = new object[]
                {
                    new Dictionary<string, object>
                    {
                        ["id"] = "root",
                        ["component"] = "Button",
                        ["child"] = "label",
                        ["action"] = new Dictionary<string, object>
                        {
                            ["event"] = new Dictionary<string, object>
                            {
                                ["name"] = "submit",
                                ["context"] = new Dictionary<string, object>
                                {
                                    ["currency"] = new Dictionary<string, object> { ["@path"] = "/currency" }
                                }
                            }
                        }
                    },
                    new { id = "label", component = "Text", text = "Submit" }
                }
            }
        });

        using var state = new A2uiRendererState(session, catalogs, "s");
        var root = state.GetRootNode();
        if (root is null)
            return Fail("Root node missing.");

        var result = state.Resolver.Invoke(root, "action");
        if (result.Error is not null)
            return Fail($"Action failed: {result.Error.Message}");
        if (result.Message is null || !result.Message.Envelope.TryGetProperty("action", out var action))
            return Fail("Action message missing.");
        if (!action.TryGetProperty("context", out var context) ||
            !context.TryGetProperty("currency", out var currency) || currency.GetString() != "NGN")
            return Fail("Action context not resolved.");

        _ = await RenderSurface(session, catalogs, "s");
        return 0;
    }

    private static async Task<int> TestUserActivation()
    {
        using var session = CreateSession(out var catalogs);
        var opened = false;
        var functions = new FunctionEvaluator(catalogs, uri => opened = true);
        Apply(session, new
        {
            version = "1.0",
            createSurface = new
            {
                surfaceId = "s",
                catalogId = CatalogRegistry.BasicCatalogId,
                components = new object[]
                {
                    new Dictionary<string, object>
                    {
                        ["id"] = "root",
                        ["component"] = "Button",
                        ["child"] = "label",
                        ["action"] = new Dictionary<string, object>
                        {
                            ["functionCall"] = new Dictionary<string, object>
                            {
                                ["@call"] = "openUrl",
                                ["args"] = new Dictionary<string, object> { ["url"] = "https://example.test/ngn" }
                            }
                        }
                    },
                    new { id = "label", component = "Text", text = "Open" }
                }
            }
        });

        using var state = new A2uiRendererState(session, catalogs, "s", functions);
        var root = state.GetRootNode();
        if (root is null)
            return Fail("Root node missing.");

        var refused = state.Resolver.Invoke(root, "action", userInitiated: false);
        if (refused.Error is null)
            return Fail("openUrl should fail without user activation.");

        var allowed = state.Resolver.Invoke(root, "action", userInitiated: true);
        if (allowed.Error is not null)
            return Fail($"openUrl should succeed with activation: {allowed.Error.Message}");
        if (!opened)
            return Fail("openUrl handler was not called.");

        _ = await RenderSurface(session, catalogs, "s", functions);
        return 0;
    }

    private static async Task<int> TestCleanupReleasesSubscriptions()
    {
        using var session = CreateSession(out var catalogs);
        Apply(session, new
        {
            version = "1.0",
            createSurface = new
            {
                surfaceId = "s",
                catalogId = CatalogRegistry.BasicCatalogId,
                components = new[] { new { id = "root", component = "Text", text = "Hi" } }
            }
        });

        var state = new A2uiRendererState(session, catalogs, "s");
        var calls = 0;
        using (state.Subscribe(state.GetRootNode()!.InstanceId, () => calls++))
        {
            Apply(session, new
            {
                version = "1.0",
                updateComponents = new
                {
                    surfaceId = "s",
                    components = new[] { new { id = "root", component = "Text", text = "Changed" } }
                }
            });
        }

        var before = calls;
        Apply(session, new
        {
            version = "1.0",
            updateComponents = new
            {
                surfaceId = "s",
                components = new[] { new { id = "root", component = "Text", text = "Again" } }
            }
        });

        state.Dispose();
        return calls == before ? 0 : Fail("Listener was not removed on unsubscribe/dispose.");
    }

    private static SurfaceSession CreateSession(out CatalogRegistry catalogs)
    {
        catalogs = new CatalogRegistry();
        return new SurfaceSession(catalogs);
    }

    private static async Task<string> RenderSurface(SurfaceSession session, CatalogRegistry catalogs, string surfaceId,
        FunctionEvaluator? functions = null)
    {
        var services = new ServiceCollection();
        services.AddLogging();
        await using var renderer = new HtmlRenderer(services.BuildServiceProvider(), NullLoggerFactory.Instance);

        var parameters = ParameterView.FromDictionary(new Dictionary<string, object?>
        {
            [nameof(A2uiSurface.Session)] = session,
            [nameof(A2uiSurface.SurfaceId)] = surfaceId,
            [nameof(A2uiSurface.Catalogs)] = catalogs,
            [nameof(A2uiSurface.Implementations)] = BasicCatalogRenderers.CreateRegistry(),
            [nameof(A2uiSurface.Functions)] = functions
        });

        return await renderer.Dispatcher.InvokeAsync(async () =>
        {
            var output = await renderer.RenderComponentAsync<A2uiSurface>(parameters);
            var html = output.ToHtmlString();
            await output.QuiescenceTask;
            return html;
        });
    }

    private static void Apply(SurfaceSession session, object message)
    {
        var bytes = JsonSerializer.SerializeToUtf8Bytes(message, new JsonSerializerOptions(JsonSerializerDefaults.Web));
        ApplyBytes(session, bytes);
    }

    private static void ApplyJson(SurfaceSession session, string json) =>
        ApplyBytes(session, Encoding.UTF8.GetBytes(json));

    private static void ApplyBytes(SurfaceSession session, byte[] bytes)
    {
        if (!WireMessage.TryDecode(bytes, WireDirection.AgentToRenderer, out var wire, out var diagnostic))
            throw new InvalidOperationException(diagnostic?.Message ?? "Invalid wire message.");
        var rejection = session.Apply(wire!);
        if (rejection is not null)
            throw new InvalidOperationException(rejection.Message);
    }

    private static int Fail(string message)
    {
        Console.Error.WriteLine(message);
        return 1;
    }
}