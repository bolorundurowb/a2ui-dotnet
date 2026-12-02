# Agent quickstart

Start with an `A2UI.Agent` console consumer using the [local SDK packages](README.md#use-the-local-packages). This example negotiates the Basic Catalog, sends a deterministic first turn, then parses a scripted Direct JSON response across arbitrary chunk boundaries for the second turn. `RequestProcessor` defaults to Express for prompts and response parsing; this sample still compiles Direct JSON explicitly for the opening turn. The renderer is an in-process Core session so the example runs without model credentials.

```csharp
using A2UI.Agent;
using A2UI.Core;

var catalogues = new CatalogRegistry();
using var renderer = new SurfaceSession(catalogues);
var capabilities = catalogues.CreateRendererCapabilities();
if (RequestProcessor.Negotiate(catalogues, capabilities.Value, acceptInline: false, out var request,
    format: InferenceFormatKind.DirectJson) is { } negotiationError)
    throw new InvalidOperationException(negotiationError.ToString());

using var mirror = request!.CreateSession();
using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(10));
var cancellation = timeout.Token;
var surfaceId = Guid.NewGuid().ToString("N");

// Construct a deterministic turn from application-owned input.
var opening = $$$"""
    {"version":"1.0","createSurface":{
      "surfaceId":"{{{surfaceId}}}","catalogId":"{{{CatalogRegistry.BasicCatalogId}}}",
      "components":[{"id":"root","component":"Text","text":"Booking pending"}]
    }}
    """;
if (DirectJson.Compile(opening, catalogues, out var messages) is { } compileError)
    throw new InvalidOperationException(compileError.ToString());
if (mirror.Prepare(messages, out var prepared, cancellation) is { } prepareError)
    throw new InvalidOperationException(prepareError.ToString());

using (var turn = prepared!)
{
    turn.Commit(cancellation);
    while (turn.NextMessage is { } message)
    {
        await DeliverAsync(message);
        turn.Acknowledge(message);
    }
}

// Consume one scripted provider response. A real host uses request.Prompt
// when building the provider request and passes its ordered chunks to Read.
var stream = new DirectJsonStream(mirror, maxCharacters: 16_384);
var response = DirectJson.Wrap([
    new("Appointment confirmed."),
    new($$$"""{"version":"1.0","deleteSurface":{"surfaceId":"{{{surfaceId}}}"}}""", IsPayload: true)
]);
for (var offset = 0; offset < response.Length; offset += 17)
    await ConsumeAsync(response.Substring(offset, Math.Min(17, response.Length - offset)));
await ConsumeAsync("", final: true);

if (renderer.TryGetSurface(surfaceId, out _) || mirror.TryGetSurface(surfaceId, out _))
    throw new InvalidOperationException("The closing turn left a live surface.");
Console.WriteLine("Agent batch and streaming turns passed.");

async Task ConsumeAsync(string chunk, bool final = false)
{
    var diagnostic = stream.Read(chunk, out var parts, final, cancellation);
    foreach (var part in parts)
    {
        if (part.Text is { } text)
            Console.Write(text);
        if (part.Messages is { } batch)
            foreach (var message in batch)
                await DeliverAsync(message);
    }
    if (diagnostic is not null)
        throw new InvalidOperationException(diagnostic.ToString());
    if (final)
        Console.WriteLine();
}

Task DeliverAsync(WireMessage message)
{
    // Replace this with an awaited write to the renderer transport.
    if (renderer.Apply(message, cancellation) is { } error)
        throw new InvalidOperationException(error.ToString());
    return Task.CompletedTask;
}

```

- Keep one mirror per renderer conversation. Use `RequestProcessor.Fixed` when both sides agree on a fixed registry. For negotiation, use the selected catalogues. In this example the Basic Catalog is the only candidate, so the original registry also works for compiling the deterministic batch.
- A batch validates before commit. Confirm delivery before acknowledging each message. A committed batch with an interruption retains its unsent suffix through `RendererState.PendingDelivery`. Choose a reconnect contract that reflects whether the renderer kept its state and how the transport confirms delivery.
- A stream can return an accepted prefix alongside a terminal diagnostic. Deliver the prefix in order, handle the failure and settle the conversation according to your reconnect policy. Await delivery before reading the next chunk. For example, the [SSE sample](../../samples/AspNetCoreSse/README.md) discards interrupted sessions and starts with fresh IDs.
- Use `RequestProcessor.CreateMessageProcessor` to route returned actions, errors and RPC. The application authenticates the owner, validates submitted values for its business operations, and configures its provider, timeouts, transport and durable state.

## Use Express

Express is the default for fixed and negotiated requests. Send `request.Prompt.Text` to the model. Use `request.Prompt.ToSkillFile()` for a complete skill or `AgentSkillGenerator` for separate syntax and catalogue skills. See [Express prompts](../express-prompts.md) for example batches and format selection.

For a complete response, call `request.ParseResponse` with a mirror from `request.CreateSession()` and commit and acknowledge the returned turn as above. For incremental output, use `new ExpressStream(mirror)` and deliver the parts in order before reading another chunk. Pass `progressiveKeys: []` to emit only completed values. With progressive text enabled, a later explicit component ID can leave a provisional value on the renderer even after the Agent mirror replaces it. Supply the ID before the partial text to avoid that difference.

See the [compatibility matrix](../compatibility.md#required-stable-coverage) for Direct JSON, Express batch, Express streaming and macros.

## Connect to a 0.9.1 renderer

A2UI 1.0 remains the default for `RequestProcessor` and the stable release target. To connect to a 0.9.1 peer, call `DirectJson.CompileV091(raw, out var messages)` with one unwrapped Direct JSON envelope or an ordered array. On success, send each JSON envelope in order over your app's transport. Use the wire spelling your peer expects in `raw`. The compiler preserves both `v0.9` and `v0.9.1`.

When the renderer returns an action or error, pass the complete UTF-8 envelope to `DirectJson.ParseV091RendererMessage(utf8, out var message)`. Both methods return a diagnostic on failure and `null` on success. The host handles delivery, dispatch and session state.

For framed model output, `DirectJson.ParseV091Response` returns conversational text and raw JSON arrays. Pass each payload to `CompileV091` to validate its messages before delivery. Read legacy request metadata with `CatalogNegotiation.TryReadV091Capabilities`. Both legacy wire spellings use the `v0.9` entry under `a2uiClientCapabilities`. Pass the entry to `CatalogNegotiation.TrySelectV091Catalog` to choose a registered catalogue in peer preference order and optionally merge inline definitions.

Batch validation covers the pinned Basic Catalogue. Streaming, custom catalogue validation and stateful validation remain pending. [Headless round-trip example](../../tests/Interop/README.md#a2ui-091-agent-replay)
