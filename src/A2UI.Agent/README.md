# A2UI.Agent

A provider-neutral SDK for building A2UI 1.0 agents in .NET. Use it to turn model output into validated A2UI messages and handle messages returned by the renderer.

- Negotiate renderer capabilities and catalogues, then generate prompts for the selected catalogue.
- Compile and validate Direct JSON or Express output in batch or as a stream.
- Process returned user actions, diagnostics and function calls.

A2UI 1.0 is the default. For a 0.9.1 Basic Catalogue peer, opt in with `DirectJson.CompileV091` for outgoing batches and `DirectJson.ParseV091RendererMessage` for incoming actions and errors. [0.9.1 Agent usage](https://github.com/bolorundurowb/a2ui-dotnet/blob/master/docs/usage/agent.md#connect-to-a-091-renderer)

The package targets `net8.0` and brings in `A2UI.Core`. Your application supplies the model provider and transport.

- [Agent quickstart](https://github.com/bolorundurowb/a2ui-dotnet/blob/master/docs/usage/agent.md)
- [ASP.NET Core SSE sample](https://github.com/bolorundurowb/a2ui-dotnet/tree/master/samples/AspNetCoreSse)
- [Compatibility and deployment](https://github.com/bolorundurowb/a2ui-dotnet/blob/master/docs/compatibility.md)
- [API reference](https://bolorundurowb.github.io/a2ui-dotnet/api/)
