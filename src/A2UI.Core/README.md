# A2UI.Core

A headless A2UI 1.0 protocol and state engine for .NET. Use it in a renderer or another .NET application that needs to read, validate and apply A2UI messages.

- Read and write A2UI wire messages and validate updates against registered catalogues.
- Maintain surface state and resolve components, data bindings and expressions.
- Dispatch user actions and route function calls through host-provided handlers.

Use the dedicated legacy APIs for A2UI 0.9.1 peers. [Legacy compatibility](https://github.com/bolorundurowb/a2ui-dotnet/blob/master/docs/compatibility.md#a2ui-091-compatibility)

The package targets `net8.0`. Your application supplies rendering, transport and host functions.

- [Core quickstart](https://github.com/bolorundurowb/a2ui-dotnet/blob/master/docs/usage/core.md)
- [Compatibility and deployment](https://github.com/bolorundurowb/a2ui-dotnet/blob/master/docs/compatibility.md)
- [API reference](https://bolorundurowb.github.io/a2ui-dotnet/api/)
