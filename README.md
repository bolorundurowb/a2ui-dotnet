<div align="center">

<img src="docs/logo.svg" alt="A2UI for .NET logo" width="120">

# A2UI for .NET

[![Build](https://github.com/bolorundurowb/a2ui-dotnet/actions/workflows/build.yml/badge.svg?branch=master)](https://github.com/bolorundurowb/a2ui-dotnet/actions/workflows/build.yml)
[![A2UI 1.0 conformance](docs/conformance-1.0-badge.svg)](https://github.com/bolorundurowb/a2ui-dotnet/actions/workflows/conformance.yml)
[![A2UI 0.9.1 conformance](docs/conformance-0.9.1-badge.svg)](https://github.com/bolorundurowb/a2ui-dotnet/actions/workflows/conformance.yml)
[![Experimental conformance](docs/conformance-experimental-badge.svg)](https://github.com/bolorundurowb/a2ui-dotnet/actions/workflows/conformance.yml)

</div>

A community .NET SDK for [A2UI](https://a2ui.org/) (Agent-to-User Interface). Agents describe interactive interfaces in structured messages, and compatible renderers display them and send user actions back to the agent.

## Packages

| Package | Responsibility |
| --- | --- |
| `A2UI.Core` | Reads and writes A2UI messages, validates catalogues and updates, and manages surface state and data bindings. |
| `A2UI.Agent` | Negotiates catalogues, generates prompts, and validates model output in Direct JSON and Express, in batch or as a stream. Handles returned actions and function calls. |

Both packages target `net8.0`, and clean package consumers are tested on .NET 8 through 11. Installing Agent also brings in Core. [Runtime and deployment verification](docs/compatibility.md#net-package-compatibility)

## Get started

- Build and install the packages from a local feed, then run the Core, Agent or function RPC quickstart. [SDK usage guide](docs/usage/README.md)
- Run the sample to see A2UI messages delivered over server-sent events and user actions returned over HTTP. [ASP.NET Core sample](samples/AspNetCoreSse/README.md)
- Replay a scripted appointment form in both directions against the pinned Python SDKs. [Interoperability replay](tests/Interop/README.md)

## Protocol support

A2UI 1.0 is the default wire protocol and the stable release target. The Agent SDK also provides opt-in Direct JSON batch support for 0.9.1 Basic Catalogue peers. [Agent usage](docs/usage/agent.md#connect-to-a-091-renderer)

The three conformance badges report passing correctness and scaling cases for 1.0, 0.9.1, and the experimental Atom and Elemental formats. Excluded cases within each profile count towards its badge. The headless 1.0 target includes shared data model and path resolution checks. Platform renderer cases sit outside that target. [Coverage and exclusions](docs/compatibility.md#conformance-release-gate)

## Contributing

Review the [implementation plan](A2UI-DOTNET-PLAN.md) and follow the [contribution guide](CONTRIBUTING.md). Include the upstream protocol version when discussing interoperability.

## Licence

Project code is available under the MIT Licence. Imported files retain their upstream licences and notices. [Project licence](LICENSE)
