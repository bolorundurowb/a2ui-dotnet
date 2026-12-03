<div align="center">

<img src="docs/logo.svg" alt="A2UI for .NET logo" width="120">

# A2UI for .NET

[![Build](https://github.com/bolorundurowb/a2ui-dotnet/actions/workflows/build.yml/badge.svg?branch=master)](https://github.com/bolorundurowb/a2ui-dotnet/actions/workflows/build.yml)
[![A2UI.Core on NuGet](https://img.shields.io/nuget/v/A2UI.Core?label=A2UI.Core)](https://www.nuget.org/packages/A2UI.Core/)
[![A2UI.Agent on NuGet](https://img.shields.io/nuget/v/A2UI.Agent?label=A2UI.Agent)](https://www.nuget.org/packages/A2UI.Agent/)
[![A2UI 1.0 conformance](docs/conformance-1.0-badge.svg)](https://github.com/bolorundurowb/a2ui-dotnet/actions/workflows/conformance.yml)
[![A2UI 0.9.1 conformance](docs/conformance-0.9.1-badge.svg)](https://github.com/bolorundurowb/a2ui-dotnet/actions/workflows/conformance.yml)
[![Experimental conformance](docs/conformance-experimental-badge.svg)](https://github.com/bolorundurowb/a2ui-dotnet/actions/workflows/conformance.yml)

</div>

A2UI for .NET is a community SDK for building agents and integrating compatible renderers. With [A2UI](https://a2ui.org/), agents send structured UI descriptions and renderers return user actions.

- [A2UI.Core README](src/A2UI.Core/README.md) explains how to read and validate messages, manage surface state, and resolve data bindings.
- [A2UI.Agent README](src/A2UI.Agent/README.md) explains how to turn model output into validated UI updates and handle renderer replies. The Agent package includes Core as a dependency.

Both packages target `net8.0`. A2UI 1.0 is the default wire protocol. Dedicated APIs cover legacy 0.9.1 wire messages and state, including Direct JSON batches for Basic Catalogue peers. See the [compatibility matrix](docs/compatibility.md#a2ui-091-compatibility) for verification and scope.

[Install from NuGet](docs/usage/README.md#install-from-nuget), [read the documentation](https://bolorundurowb.github.io/a2ui-dotnet/) for quickstarts and samples, browse the [API reference](https://bolorundurowb.github.io/a2ui-dotnet/api/), or see the [contribution guide](CONTRIBUTING.md) for build and verification commands.

[MIT Licence](LICENSE)
