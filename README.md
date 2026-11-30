<div align="center">

<img src="docs/logo.svg" alt="A2UI for .NET logo" width="120">

# A2UI for .NET

[![Build](https://github.com/bolorundurowb/a2ui-dotnet/actions/workflows/build.yml/badge.svg?branch=master)](https://github.com/bolorundurowb/a2ui-dotnet/actions/workflows/build.yml)
[![A2UI 1.0 conformance](docs/conformance-1.0-badge.svg)](https://github.com/bolorundurowb/a2ui-dotnet/actions/workflows/conformance.yml)
[![A2UI 0.9.1 conformance](docs/conformance-0.9.1-badge.svg)](https://github.com/bolorundurowb/a2ui-dotnet/actions/workflows/conformance.yml)
[![Experimental conformance](docs/conformance-experimental-badge.svg)](https://github.com/bolorundurowb/a2ui-dotnet/actions/workflows/conformance.yml)

</div>

A community project for building [A2UI](https://a2ui.org/) (Agent-to-User Interface) agents and processing A2UI messages in .NET. A2UI lets an agent describe interactive interfaces as structured messages. A compatible renderer displays those messages and sends user actions back to the agent.

## Project status

The badges show passing correctness and scaling cases for A2UI 1.0, A2UI 0.9.1 and experimental Atom/Elemental formats. Each badge includes excluded cases in its denominator without counting them as passing. The 1.0 badge includes shared data model checks. The 0.9.1 badge tracks secondary compatibility coverage. The SDK currently accepts only 1.0 on the wire. The conformance workflow publishes the generated profile badges with each run.

The packable SDK projects target `net8.0`. The [stable release profile](docs/compatibility.md) lists planned A2UI 1.0 coverage and verification status. See the [contribution guide](CONTRIBUTING.md#build-and-verify) for build and package smoke commands.

| Package | Responsibility |
| --- | --- |
| `A2UI.Core` | Protocol messages, catalogs, validation, surface state, and data binding |
| `A2UI.Agent` | Catalog negotiation, prompt generation, and compilation of streamed model output into validated A2UI messages |

The [SDK usage guide](docs/usage/README.md) covers local package installation, Core and Agent quickstarts, RPC and deployment. The [headless replay](tests/Interop/README.md) verifies the scripted appointment form with the pinned Python peers. The [ASP.NET Core sample](samples/AspNetCoreSse/README.md) demonstrates SSE delivery and an HTTP action return channel.

## Contributing

Review the [implementation plan](A2UI-DOTNET-PLAN.md) and follow the [contribution guide](CONTRIBUTING.md). Include the upstream protocol version when discussing interoperability.

## License

Project code is available under the [MIT License](LICENSE). Any imported third-party files carry their applicable upstream licenses and notices.
