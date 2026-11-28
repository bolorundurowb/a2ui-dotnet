using System.Text.Json;
using A2UI.Core;
using A2UI.Renderer.Blazor;
using BlazorRenderer.Components;

var builder = WebApplication.CreateBuilder(args);
builder.Services.AddRazorComponents().AddInteractiveServerComponents();
var app = builder.Build();

if (!app.Environment.IsDevelopment())
    app.UseExceptionHandler("/Error");

app.UseStaticFiles();
app.UseAntiforgery();
app.MapRazorComponents<App>().AddInteractiveServerRenderMode();

app.MapPost("/a2ui/apply", (ApplyRequest request) =>
{
    var registry = AppState.Catalogs;
    var session = AppState.Session;
    var bytes = JsonSerializer.SerializeToUtf8Bytes(request.Envelope, AppState.JsonOptions);
    if (!WireMessage.TryDecode(bytes, WireDirection.AgentToRenderer, out var message, out var diagnostic))
        return Results.BadRequest(diagnostic?.Message ?? "Invalid envelope.");
    var rejection = session.Apply(message!);
    return rejection is null ? Results.Ok() : Results.BadRequest(rejection.Message);
});

app.MapGet("/a2ui/data/{surfaceId}", (string surfaceId) =>
{
    if (!AppState.Session.TryGetSurface(surfaceId, out var snapshot) || snapshot is null)
        return Results.NotFound();
    return Results.Json(snapshot.DataModel, AppState.JsonOptions);
});

app.Run();

internal sealed record ApplyRequest(JsonElement Envelope);

internal static class AppState
{
    internal static readonly CatalogRegistry Catalogs = new();
    internal static readonly SurfaceSession Session = new(Catalogs);
    internal static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    internal const string DemoSurfaceId = "demo";
}