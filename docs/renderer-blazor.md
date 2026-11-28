# Blazor renderer framework adapter

This guide describes the first .NET renderer framework adapter for [A2UI Core](../src/A2UI.Core). It follows the pinned [framework adapter blueprint](https://github.com/a2ui-project/a2ui/blob/main/blueprints/modules/a2ui_framework_adapter.blueprint.md) at upstream `main` (blob `21d475d6c3dead174453544fe7f2e94a1656929d`).

## Framework selection (proposed)

**Proposed (pending maintainer confirmation):** ship Blazor Server as the first adapter.

| Candidate | Rationale |
| --- | --- |
| Blazor Server / Web | MIT shared framework (`Microsoft.AspNetCore.App`), first-class components, `HtmlRenderer` for headless tests without third-party packages, aligns with the existing ASP.NET Core SSE sample. |
| WPF / WinUI | Strong desktop story but no web sample parity and a separate accessibility stack. |
| MAUI | Cross-platform but heavier tooling and test cost for an initial adapter. |

Blazor is an initial candidate in [#36](https://github.com/bolorundurowb/a2ui-dotnet/issues/36); this implementation exercises the adapter pattern while the choice remains open.

## Package layout

The adapter lives in `A2UI.Renderer.Blazor` and references only `A2UI.Core`. Framework dependencies stay inside the adapter (`Microsoft.AspNetCore.App`). The project sets `IsPackable` to **false** until packaging and ownership are decided.

```text
src/A2UI.Renderer.Blazor/
  A2uiSurface.razor          # surface host and resolver lifecycle
  A2uiNodeView.razor         # recursive node dispatcher
  A2uiRendererState.cs       # NodeResolver ownership and subscriptions
  ComponentRenderRegistry.cs # catalog type → renderer map
  AccessibilityAttributes.cs # @accessibility → aria-*
  Basic/                     # pinned Basic Catalog implementations (subset)
```

## Public API

| Type | Role |
| --- | --- |
| `A2uiSurface` | Root component: takes `SurfaceSession`, `SurfaceId`, `CatalogRegistry`, optional `FunctionEvaluator`, raises `OnAction` / `OnError`. |
| `A2uiRendererState` | Owns `NodeResolver`, exposes `GetNode` / `GetRootNode`, `Subscribe` for per-node refresh, disposes the resolver on teardown. |
| `ComponentRenderRegistry` | Registers `ComponentRenderer` delegates by catalog component name. |
| `BasicCatalogRenderers` | Default Basic Catalog set: `Text`, `Column`, `Row`, `Button`, `TextField`, `CheckBox`. |
| `A2uiFallbacks` | Optional `pending` / `error` placeholders (blueprint §4.4). |
| `AccessibilityAttributes` | Maps resolved `@accessibility` to `aria-label`, `aria-description`, `aria-live`, `aria-hidden`. |
| `ResolvedNodeExtensions` | Reads resolved props (strings, children, writable bindings, actions). |

The adapter reads only the Core **Node API** (`NodeResolver`, `ResolvedNode`). It does not parse wire JSON or evaluate expressions itself.

## Runnable sample

```powershell
dotnet run --project samples/BlazorRenderer -c Release -- --urls http://127.0.0.1:5090
```

Open `http://127.0.0.1:5090`. The page seeds a demo surface with NGN-first amounts, a writable amount field, a checkbox, and a pay button that emits an `action` message.

## Automated tests

Tests use `Microsoft.AspNetCore.Components.Web.HtmlRenderer` (no bUnit). From the repository root:

```powershell
dotnet run --project tests/A2UI.Renderer.Blazor.Tests -c Release
```

Coverage includes static text render, ARIA mapping, data-model write-back, action dispatch, `openUrl` user activation, and subscription cleanup.

## Blueprint fixture exclusions (legacy)

This adapter targets **A2UI 1.0** only. The blueprint gallery and conformance cases for **v0.9 / v0.9.1** catalogs, deprecated `./v0_8` entry points, and axe-core / implicit-label platform checks are **not** ported here. Core conformance still owns wire and resolved-node behaviour; the adapter does not re-run `conformance/core/accessibility.yaml` against HTML.

| Blueprint area | Status |
| --- | --- |
| v0.9 dual-read `accessibility` vs `@accessibility` | Excluded (stable profile uses 1.0 only). |
| Full Basic Catalog (Image, Tabs, Modal, …) | Not implemented in this change; subset only. |
| Gallery app three-column UX | Not implemented; sample + tests replace it for now. |
| Custom fallbacks integration tests | API present; dedicated tests not added. |
| Progressive placeholder `pending` nodes | Depends on Core placeholder nodes; .NET Core mounts known components only. |

## Verification status

| Check | Status |
| --- | --- |
| `dotnet build A2UI.slnx -c Release` | Passed on Windows with 0 warnings. |
| Blazor adapter tests (`HtmlRenderer`) | Passed via `dotnet run --project tests/A2UI.Renderer.Blazor.Tests -c Release`. |
| Sample HTTP smoke | `GET /` returned 200 on `http://127.0.0.1:5090` after `dotnet run --project samples/BlazorRenderer`. |
| NuGet package smoke | Adapter excluded (`IsPackable=false`); `scripts/Test-SdkPackages.ps1` still packs only Core and Agent. |
| Trimming / Native AOT on adapter | Not verified. |
| Full blueprint §8 matrix | Partially covered by tests; see exclusions above. |

Update this table in the PR after checks run on the maintainer's machine.