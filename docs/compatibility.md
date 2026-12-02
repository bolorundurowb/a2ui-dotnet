# A2UI 1.0 stable release profile

This matrix defines the first stable release target. The current implementation verifies the Core wire codec, catalog registry and ordered surface state through package smoke tests and selected pinned upstream fixtures. Protocol coverage requires the applicable pinned suites and the two-way scripted interoperability replay. See the [upstream baseline](../upstream/README.md) and the [SDK usage guide](usage/README.md).

## First consumer scenario

Assume a .NET appointment-booking backend and an upstream Python Core headless test client. Use the pinned Basic Catalog for the first replay. Also exercise a small registered custom catalog and a mixed-catalog surface before claiming custom catalog coverage. The replay uses an in-process bridge and a scripted provider with synthetic data. The [ASP.NET Core sample](../samples/AspNetCoreSse/README.md) demonstrates ordered SSE delivery and a POST return channel. Model clients, credentials, transport, durable state and business effects belong to the host.

The first turn negotiates capabilities, creates the form and sends separate component and data updates. The client edits a field, reorders a templated list and returns the submit action with resolved context and opted-in data. The next turn confirms the submission and deletes the surface. Replay both .NET Agent → upstream Core and upstream Agent → .NET Core. The [scripted replay](../tests/Interop/README.md) runs both directions in package CI with Python Core 0.7.0 and Python Agent 0.12.0 from upstream revision `d63fd4306da7c3ffb0c8d2b5d5ef5d4507605dbe`. The replay verifies the Basic Catalog form, local edits, template reordering, opted-in data-model sync, cleanup and RPC success and failures in both directions. A named production integration remains pending.

## Required stable coverage

| Area | Release target | Verification |
| --- | --- | --- |
| Core wire and state | A2UI 1.0 in both directions, including versioned metadata, ordered surface lifecycle, strict and progressive graph validation, JSON Pointer updates and reactive bindings, expressions and scopes. | All applicable pinned 1.0 agent-to-renderer, common type and reserved key cases pass, together with selected lifecycle and topology cases and all pinned 1.0 pointer and deletion cases. Seven pinned 1.0 node resolution cases pass, including three metadata cases adapted to the pinned `@metadata` spelling. The dispatch-metadata case uses a bare component `metadata` property. 24 node resolution cases load the v0.9.1 Basic Catalog, which the pinned manifest does not import. Nested scope, occurrence identity and scoped write-back have focused 1.0 smoke coverage. The scripted Python replay covers this path. |
| Core catalogs and interaction | Basic Catalog components and portable functions, offline registered custom and mixed catalogs, resolved accessibility attributes, actions, diagnostics and owner-scoped data sync. Host-bound functions use explicit registration. | Basic Catalog serialization and mixed-catalog validation smoke checks pass. The Basic Catalog functions run through `FunctionEvaluator` and `BasicFunctions` using the A2UI regular expression dialect, and reactive check rules report results on resolved nodes. The 1.0 function and validation result cases pass. Six legacy 0.9 function cases are excluded. Locale selection supports en-US only. A `NodeResolver` created with a `FunctionCallRouter` sends agent calls in properties and checks to the agent, reports a check that waits for an answer as pending, and cancels the calls of detached nodes. `ActionDispatcher` resolves event and function actions at invocation time. `RendererError` maps rejections to the wire error codes. `SurfaceSession` reports opt-in data model metadata and `CatalogRegistry` reports renderer capabilities. 22 of 24 error response cases and 15 of 18 action cases pass, including local data mutation without an outbound action and a redacted host exception. The error response exclusions are one 0.9 case and one case that needs UAX #31 component IDs. Three action cases use 0.9 syntax and are excluded. Host-implemented functions are registered with `FunctionEvaluator.RegisterHostFunction`. The scripted Python replay covers the Basic Catalog action and data-model sync. |
| RPC | Agent → renderer calls and renderer → agent calls, each with replies in the opposite direction. Validate caller, activation and arguments. Cover correlation, errors, cancellation and reactive sharing. | `AgentFunctionClient` correlates calls to the agent, with a configurable per-client pending call limit and duplicate, no listener, timeout, cancellation, disposal and late reply handling. The pinned catalogue schema reserves user activation for renderer-only functions. `RendererFunctionHandler` answers calls from the agent. `FunctionCallRouter` sends calls the renderer cannot run to the agent, and shares, caches and cancels them as the protocol describes. 30 of 33 `rpc_functions` cases and 41 of 43 `agent_function_routing` cases pass. The action fixtures verify delivery of the correlated result and preservation of earlier host effects when a remote step fails. Template fixtures verify partial text with an expression error and local-only resolution in the selected catalogue. Excluded are two cases whose catalogue the pinned schema rejects, two legacy 0.9 cases and one case with a NaN argument. The component binding and action cases, and the pending check routing case, also run through mounted nodes. For those runs the harness declares the remote functions without an implementation, because Core rejects calls to undeclared functions, and renames bare `checks` to `@checks`, as the pinned schema requires. The Agent renderer RPC suite passes 29 of 30 cases. The scripted Python replay covers this path. |
| Agent runtime | Capability and catalog negotiation, fixed and negotiated catalogs, policy-gated inline catalogs, pruning, prompts, examples and skills. Validate deterministic and generated messages through Core. Route actions, diagnostics and RPC across turns. | The pinned inbound agent-function suite passes 62 of 64 cases. Two fixtures expect lookup without the required resolved catalogue ID. The replay verifies agent output, actions and RPC across turns. See the conformance report for individual capability, catalogue, prompt and skill cases. |
| Direct JSON | Batch compile, decompile and response parsing, plus incremental streaming with ordered text and UI, partial-result diagnostics, cancellation and size limits. | The pinned 1.0 compile, decompile, response parsing and streaming cases pass, including all 15 mixed-catalog batch cases and 57 streaming cases. The 82 v0.8 and v0.9 streaming cases are excluded as legacy. Smoke tests cover cancellation, limits, recovery and differential comparison against the original parser, including retained and encoded cumulative previews. All four streaming timing cases pass. See [Direct JSON streaming performance](#direct-json-streaming-performance). |
| Express | Batch compile, decompile, wrapping, response parsing and prompt generation with the Basic Catalog golden corpus. | Batch compile, decompile, wrapping and response parsing pass 218 of the 222 pinned cases in `conformance/agent/express`. The four exclusions use v0.9 catalogs. All 43 Basic Catalog examples round-trip through the public .NET APIs. On .NET 8.0.34, the unmodified input messages produced identical Express text and ordered output envelopes, including component order, with no diagnostics compared with Python Agent 0.12.0 and the Python Agent source at the pinned revision. The round-trip comparison with the original messages folds initial updates into surface creation and uses the canonical root path, as in the pinned Python test. 19 of the 20 Express mixed-catalog cases and all four Express renderer state cases pass, and the remaining mixed-catalog case uses a v0.9 catalog. The compile growth case passes at 4.24 times the time for four times the size (limit 8). All applicable Express prompt, skill and request-processor cases pass. `RequestProcessor.DefaultFormat` is Express; set it or pass an explicit format when Direct JSON is required. See [Express prompts](express-prompts.md). |
| Express streaming | Incremental parsing and emission, ordered text and UI, and diagnostics for partial or malformed output. | All 41 pinned Express streaming cases pass through the public .NET stream and independently through the upstream conformance harness with Python Agent 0.12.0 and the pinned Python Agent source, both using Python Core 0.7.0. Both harnesses check the same expected output for each chunk. The pinned Express scaling suite contains one compile case and no streaming timing cases. The compile case passed at 4.34× against the 8× limit on macOS arm64 with .NET 8.0.14. When an explicit ID follows progressively emitted text, Express follows the pinned peer and restores or removes the provisional component in the Agent mirror. A renderer that has already applied the provisional update can retain it. Pass the ID before the progressive text or disable partial values with an empty list of progressive keys. [#33](https://github.com/bolorundurowb/a2ui-dotnet/issues/33) |
| Agent macros | Catalog-aware expansion with scoped IDs, nested macros and shared Core validation. | `MacroExpander` passes 45 of the 46 pinned macro cases that use a 1.0 envelope. The 24 v0.9 cases and one case that sends `"@catalogId": null` are excluded. See [Agent macros](#agent-macros). |
| Typesafe builder (optional) | Hierarchical v1.0 Basic Catalog authoring, deterministic flattening, and wire envelope packaging outside the first stable release profile. | All 11 pinned v1.0 cases in `conformance/agent/builder/builder.yaml` pass through `ComponentFlattener`, `BuilderEnvelopes` and the Basic Catalog builder types on .NET 8.0.34 for Windows x64. The 11 legacy v0.9 twin cases remain excluded. See [Typesafe builder](#typesafe-builder). |
| Trimming and Native AOT | Preserve support in the Core and Agent API design. Verify headless consumers for each claimed deployment target. | Separate clean consumers of the Core and Agent NuGet packages published and ran successfully on Windows x64 with trimming and Native AOT on .NET 8.0.34 and .NET 10.0.15. See [.NET package compatibility](#net-package-compatibility). |

## Conformance release gate

The stable release requires every applicable case to pass in the pinned
correctness and scaling inventories. An exclusion has a specific profile or
fixture reason. Pending cases in the stable profile stay applicable and block the release. The first
stable profile excludes legacy A2UI v0.x and the experimental Atom and Elemental
inference formats. All six pinned streamed-answer cases pass through
`RequestProcessor.OpenStreamedAnswer` using a headless `RendererState`.

The macOS arm64 Release runs on .NET 8.0.14 cover 1,938 cases from upstream
revision `d63fd4306da7c3ffb0c8d2b5d5ef5d4507605dbe`.
Each case counts once in the run mode that applies to it.

| Suite and run | Passed | Failed | Pending | Excluded | Total |
| --- | ---: | ---: | ---: | ---: | ---: |
| Core correctness | 741 | 0 | 0 | 121 | 862 |
| Agent correctness | 962 | 0 | 4 | 99 | 1,065 |
| Core scaling | 2 | 0 | 0 | 1 | 3 |
| Agent scaling | 8 | 0 | 0 | 0 | 8 |
| **Total** | **1,713** | **0** | **4** | **221** | **1,938** |

The 1.0 badge includes 1,466 cases, including the shared data model and
path-resolution cases. Of those, 1,402 pass and 64 are excluded. The message processor harness adapts
three transitional component metadata fixtures to `@metadata` and four
transitional catalogue-routing fixtures to `@catalogId`. The adaptation applies
only to component envelope fields in those named fixtures. See the
[pinned message processor fixtures](https://github.com/a2ui-project/a2ui/blob/d63fd4306da7c3ffb0c8d2b5d5ef5d4507605dbe/conformance/core/message_processor_v1_0.yaml).

The badge and release gate cover the headless SDK. The full reports retain
22 framework adapter cases and one platform accessibility case under the
separate `renderer` profile for traceability.

Four path-resolution cases from the 0.9 suite run through the current scoped
data API. Two node fixtures use the 1.0 Basic Catalogue and its `@path` binding
syntax with their original assertions. The 64 exclusions include 27 cases
from the legacy fixture review, one unchecked scaling case, and 36 fixture or
SDK behaviour differences. The legacy review still includes the five 1.0
streaming cases filed in the upstream legacy suite. The correctness and
scaling reports carry the reason for each exclusion.

Run the release check using both reports. [Conformance commands](../CONTRIBUTING.md#pinned-conformance-and-schema-comparison)

## Experimental inference formats

`A2UI.Agent.Experimental.Atom` and `A2UI.Agent.Experimental.Elemental` expose
opt-in batch `Compile` and `Decompile` APIs for unwrapped inference blocks.
Both emit and validate A2UI 1.0 messages through the existing SDK. The pinned
Atom suite passes all seven cases and the Elemental suite passes all eight,
including decompile round trips and diagnostics for unknown components. These
cases cover nested surface creation, data model updates and surface deletion.
This verification covers the pinned batch fixtures. The Python peer also has
prompt generation, response framing and notation extensions beyond these fixtures.

## Core catalog verification

The earlier catalogue verification run against upstream revision `d63fd4306da7c3ffb0c8d2b5d5ef5d4507605dbe` passed 595 Core and 689 Agent cases on .NET 8.0.34 for Windows x64. It recorded 268 Core and 308 Agent exclusions, with 2 Core and 76 Agent cases pending and no failures. The Core run includes all ten composition cases, the additional validator and recursion cases, and the out-of-scope `@index` check. The Agent total includes all four skill export cases in `conformance/agent/skill.yaml`.

| Coverage | Passed | Excluded |
| --- | ---: | ---: |
| A2UI 1.0 catalog loading, including metadata | 25 | 9 |
| Mixed catalog fixtures | 2 | 6 |
| Message processor catalog and function routing group | 19 | 9 |
| Renderer capabilities, with and without inline catalogs | 2 | 0 |

The published 1.0 Basic, MCP and VegaChart definitions load with their references resolved offline against the document and the embedded shared types. Bundled schema generation is tracked in [#67](https://github.com/bolorundurowb/a2ui-dotnet/issues/67). The conformance report records exclusions for legacy routing, abstract per-surface catalog selection, and fixtures that disagree with the pinned schema. For example, the function override fixture in `multi_catalog.yaml` references an undefined local `#/$defs/DynamicString`. The harness supplies the pinned `common_types.json#/$defs/DynamicString` reference and checks the resolved value through `NodeResolver`.

The Core smoke check covers a Unicode component and function argument schema, rejection of an invalid argument name, a renderer function that requires user activation, and explicit component routing on a mixed catalog surface.

## Agent inbound messages

Use `AgentFunctions.Register` to add host function declarations to the agent's copy of a catalogue before negotiation. Use `RequestProcessor.CreateMessageProcessor` to bind those handlers to the selected catalogues, then pass renderer envelopes to `ProcessAsync`. Action, error and renderer-function response callbacks receive validated messages. A missing callback or a callback that declines leaves the message available to the host. An agent function call produces a correlated `agentFunctionResponse` with a value or an RPC error.

The renderer enforces any catalogue-declared user activation requirement before sending an agent function call. The host authenticates the renderer, isolates conversations and owns model retries, business side effects and storage.

Against pinned revision `d63fd4306da7c3ffb0c8d2b5d5ef5d4507605dbe`, 62 of 64 `agent_functions.yaml` cases pass. The two exclusions are
`test_handle_agent_function_without_catalog_id_runs_the_only_match` and
`test_handle_agent_function_without_catalog_id_and_no_match`. Both omit
`callFunction.catalogId`. The pinned 1.0 protocol requires the resolved ID on
renderer-to-agent RPCs, so the SDK returns `INVALID_FUNCTION_CALL` in both cases.
The package smoke regression exercises an omitted ID with one registered handler. The complete Windows x64 Release run on .NET 8.0.34 passed 510 Core and 315 Agent cases with 355 Core and 715 Agent exclusions and no failures. The clean Agent package smoke check opens a form, routes a returned action, serves an agent function and closes the form in the second turn.

The pinned agent-functions catalogue fixture has no components and omits `$defs.anyComponent`. When populating a catalogue's schema unions, registration supplies a false union for an empty component set. The fixture's function declarations are kept intact. [Pinned catalogue fixture](https://github.com/a2ui-project/a2ui/blob/d63fd4306da7c3ffb0c8d2b5d5ef5d4507605dbe/conformance/test_data/catalogs/agent_functions_catalog_v1_0.json)

## Mixed-catalog Direct JSON

On a surface without a default catalog, the batch compiler and response parser resolve each unqualified component and component function by its name across the active catalogs. Shared names need an explicit override. Compiled messages identify the component catalog with `@catalogId` and the function catalog with `catalogId`. A surface that explicitly declares a default retains that default, including when an unqualified nested RPC call uses it.

The pinned inference fixture `test_direct_json_compile_same_component_name_in_two_catalogs` uses bare `catalogId` on `Badge` instances. A2UI 1.0 wire routing uses `@catalogId`. The inference parser accepts the fixture spelling on mixed surfaces and emits the wire spelling. The harness compares against the corresponding wire field. The RPC fixtures keep an explicitly supplied surface default and reject an unqualified nested call on a surface without one. [Pinned mixed-catalog Direct JSON fixtures](https://github.com/a2ui-project/a2ui/blob/d63fd4306da7c3ffb0c8d2b5d5ef5d4507605dbe/conformance/agent/multi_catalog_formats.yaml)

All 15 Direct JSON cases in the pinned mixed-catalog suite pass. The Windows x64 Release run on .NET 8 passed 510 Core and 360 Agent cases with 355 Core and 670 Agent exclusions and no failures.

## Agent calls to renderer functions

Create one `RendererFunctionClient` per conversation with `RequestProcessor.CreateRendererFunctionClient` to validate calls against the negotiated catalogues. Send the returned invocation's `Message` through the application transport and await its `Result`. Route replies from `CreateMessageProcessor`'s `onRendererFunctionResponse` callback to `TryHandleResponse`. Dispose the client at the end of the conversation to fail outstanding calls. Calls expire after 30 seconds and the client allows up to 256 pending calls by default. Both defaults are configurable. If supplying a call identifier, use a fresh one so that a late reply cannot be mistaken for the answer to a new call.

The Windows x64 Release run on .NET 8.0.34 passed 510 Core and 344 Agent cases, with 355 Core and 686 Agent exclusions and no failures. It includes 29 of 30 cases in `renderer_function_calls.yaml`. The remaining case constructs a `rendererOrAgent` function requiring user activation, a combination rejected during registration by the pinned A2UI 1.0 catalogue schema. [Pinned renderer function cases](https://github.com/a2ui-project/a2ui/blob/d63fd4306da7c3ffb0c8d2b5d5ef5d4507605dbe/conformance/agent/renderer_function_calls.yaml) · [Pinned catalogue schema](https://github.com/a2ui-project/a2ui/blob/d63fd4306da7c3ffb0c8d2b5d5ef5d4507605dbe/specification/v1_0/json/catalog_definition.json)

## Core state behaviour

`SurfaceSession` defaults to progressive topology validation for streamed updates. It accepts temporarily missing roots, forward references and orphans. Use `GraphValidationOptions.Strict` to require a complete reachable graph after each nonempty component batch. Both modes enforce composition, cycles and a 50-edge graph nesting limit before committing. Optional per-call rules belong to the `agent_renderer_app` feature and are outside the first stable profile. Pass a second argument to `SurfaceSession.Apply` to replace the session rules for that call only. Build the value with `GraphValidationOptions.ForCall`, where each allowance you omit defaults to strict. When the argument is omitted, the session keeps its configured `GraphValidationOptions`. Progressive leaf caching still applies only when the effective rules match `GraphValidationOptions.Progressive`. Core also checks JSON container nesting in component values and data models, limits nested component function calls to five, and rejects renderer bindings or actions that call agent-only functions. A component with an explicit `@index` call may arrive before its parent in a progressive update. When the component is reachable from the root, every occurrence of it must be inside a collection template. A rejected operation preserves the previous snapshot and emits no change event.

Each session admits up to 256 live surfaces and 32 MiB of retained UTF-8 JSON
and surface and catalogue identifiers. Replacement updates and deletion free
capacity. Mounted surfaces also enforce the resolver's 10,000-occurrence limit
before committing updates. A surface that opts into data synchronisation
requires an object root. Clearing the root resets it to an empty object.

Hosts serialise calls into each session. Local `WriteData` calls and remote `updateDataModel` messages commit in call order, with the last successful write taking effect. Reads use immutable snapshots. A missing pointer returns false, and a stored JSON null returns true with a null value. A null write deletes an object member, leaves a null slot in an array, or resets the root to an empty object. Change events carry the committed snapshot and the write's pointer so consumers can refresh bindings that overlap it. Reentrant writes are rejected.

Progressive component updates share unchanged entries between snapshots. For batches of leaves, the session checks each changed component and its incoming references, including references to components that are still arriving. Structural changes and strict sessions use the full candidate graph validator.

Both pinned A2UI 1.0 progressive Core scaling workloads pass the 8× limit on Windows x64. The harness measures the UTF-8 codec and session together in Release mode. The Basic Catalog workload compares 200 and 800 updates, and the composition workload compares 1,000 and 4,000. [Pinned scaling fixtures](https://github.com/a2ui-project/a2ui/blob/d63fd4306da7c3ffb0c8d2b5d5ef5d4507605dbe/conformance/core/message_processor_scaling.yaml) · [Core scaling investigation](https://github.com/bolorundurowb/a2ui-dotnet/issues/56)

## Direct JSON streaming performance

The stream skips completed envelopes, validates newly appended components and data entries, and constructs cumulative wire messages when callers read them. The .NET 8.0.34 Windows x64 Release run passed the two Direct JSON compile cases and all four streaming timing cases. The table compares median ratios across five repeats. [Pinned scaling fixtures](https://github.com/a2ui-project/a2ui/blob/d63fd4306da7c3ffb0c8d2b5d5ef5d4507605dbe/conformance/agent/direct_json/scaling.yaml) · [#73](https://github.com/bolorundurowb/a2ui-dotnet/issues/73)

| Workload | Previous ratio | Current ratio | Limit |
| --- | ---: | ---: | ---: |
| Cumulative components | 15.88× | 3.99× | 8× |
| Single-component messages | 10.50× | 4.00× | 8× |
| Progressive data model | 13.01× | 3.83× | 8× |
| Streaming over compilation | 639.75× | 3.17× | 10× |

The timing harness discards returned parts. Hosts that deliver every preview still encode and transmit each cumulative payload.

## Core resolved nodes

`NodeResolver` exposes component metadata and resolved accessibility attributes on `ResolvedNode`, with separate change events for each. Hidden accessibility attributes propagate to descendants. After a surface is deleted, its resolver releases its subscriptions. Create a new resolver if a later surface uses the same ID.

Nested template items retain identity through insertion, reordering and removal by matching their JSON values, in list order for duplicates. For unmatched values, an unmatched occurrence at the same index survives an in-place edit. Moved nodes receive updated positions and scopes in the same notification batch. Hosts should treat occurrence IDs as opaque. Core continues to store the original wire values and unescapes doubled `@@` keys when resolving component properties.

On .NET 8.0.34 for Windows x64, the earlier node resolution verification run passed 595 Core and 689 Agent cases, with 270 Core and 384 Agent exclusions and no failures. The pinned revision is `d63fd4306da7c3ffb0c8d2b5d5ef5d4507605dbe`.

| Pinned suite | Passed | Exclusions and adaptations |
| --- | ---: | --- |
| `data_context.yaml` | 11 | The shared scope cases exercise the 1.0 snapshot API. |
| `node_resolution.yaml` | 7 | Three metadata cases use an in-memory translation of bare `metadata` to the pinned wire spelling `@metadata`. 24 cases require the legacy Basic Catalog and one dispatch-metadata case uses a bare envelope key. |
| `reserved_keys.yaml` | 10 | Both doubled-`@@` evaluation cases assert resolved properties through `NodeResolver`. |
| `accessibility.yaml` | 5 | The adapter checks explicit attributes. Implied names, platform roles and interactive states, and axe-core checks belong to a renderer adapter. The transitional bare `accessibility` case disagrees with the pinned schema and is excluded. |
| `data_model.yaml` | 52 | All cases run through `DataModel`. The cases declare a `v0.9` catalog, but the data model rules do not depend on the wire version. The upstream harness cannot tell null from a missing value, so the sparse list padding case accepts the null left in the gap as absent. `mutate_input` mutates a JSON tree that is parsed into a document, which the test disposes after the write. |

`DataModel` stores a JSON value and offers `Get`, `Set`, `Delete` and `Observe`. It reports invalid, forbidden and refused paths as `A2uiDiagnostic` values that map to the `DataError` category, and a refused write changes nothing. It collapses repeated and trailing slashes, which the wire `updateDataModel` path does not. An observer receives the new value when a write at its path, an ancestor or a descendant changes that value. It does not receive a write to an unrelated or prefix-sibling path, or a write that leaves the value equal. `DataModel.Dispose` detaches all observers but leaves the data readable and writable. Writes through `updateDataModel` share the same list rules. A write past the end of a list pads it with null up to index 10,000 and rejects a higher index with `invalidDataPath`. Deleting a path that holds no value does nothing, where it was previously rejected, and a write replaces an explicit null with a container.

[Core blueprint](https://github.com/a2ui-project/a2ui/blob/d63fd4306da7c3ffb0c8d2b5d5ef5d4507605dbe/blueprints/modules/a2ui_core.blueprint.md) · [Pinned Core fixtures](https://github.com/a2ui-project/a2ui/tree/d63fd4306da7c3ffb0c8d2b5d5ef5d4507605dbe/conformance/core)

## Agent macros

`MacroExpander` replaces each macro component in ordered 1.0 agent messages with the catalog components it stands for. Other components and messages keep their order. The root of an expansion keeps the ID of the call, and generated components are named `<call ID>__<name>_<n>`, children before parents. Each component uses the catalog from its `@catalogId`, then the catalog of the macro that emitted it, then the surface default. On a surface whose default catalog the application did not register, components that name no catalog are left alone. Expansion stops with `RecursionError` beyond `MaxDepth` (32 by default), and with `ExpansionLimitError` beyond `MaxComponents` (10,000). A macro call with unsuitable arguments stays in the output by default, or stops the expansion when `ErrorMode` is `Raise`. `CreateCatalog` and `AugmentCatalog` write catalogs that a model can use to call the macros. Validate the expansion with `RendererState.Prepare` or a `SurfaceSession`, as for any other agent messages.

On .NET 8.0.34 for Windows x64, the Release conformance run against `d63fd4306da7c3ffb0c8d2b5d5ef5d4507605dbe` passed 531 Core and 405 Agent cases, with 334 Core and 625 Agent exclusions and no failures. It is 45 more Agent passes than before the macro work. The suite in `conformance/agent/macros/macros.yaml` has 70 cases.

| Group | Cases | Result |
| --- | ---: | --- |
| 1.0 envelope, including the `v1_0` twin cases | 45 | Pass |
| `36_surface_lifecycle_delete_recreate_and_null_catalog_id` | 1 | Excluded. The pinned message schema requires `@catalogId` to be a string, so Core rejects the null before the expander sees it. |
| v0.9 envelope, which is the suite default | 24 | Excluded as outside the profile |

The harness reads `envelope_version` for each case. A case that names only a `version` or an `expander_protocol_version` uses that value, and one that names none is v0.9. These adaptations are needed to run the pinned fixtures:

- Custom catalogs refer to `common_types.json` by absolute URL. The harness changes the reference to the relative form that Core resolves offline.
- The suite describes two behaviours only as comments beside the template. `StatusBadge` and `AnnotatedBadge` upper-case `status`, and `PositiveCountCard` rejects a negative count. The harness adds both.
- The templates use the heading variants `h1` to `h3`. The pinned 1.0 Basic Catalog only has `caption` and `body`, and the 1.0 goldens use `body`, so the harness uses `body`.
- `org.a2ui.basic` is registered as another name of the Basic Catalog, because `08_surface_lifecycle_envelopes` uses it.
- `allow_missing_root` also allows orphan components, since nothing can be reachable from a root that does not exist.

Focused regression checks in the package smoke test cover ID namespacing and order, the depth and size limits, passthrough and raise modes, the reserved `Surface` name and the default macro catalog rewrite. They also check that the generated catalogs register in Core and that the expansion passes `RendererState.Prepare`. The trimmed .NET 8 and Native AOT .NET 8 deployment smoke runs include them and produced no analyser warnings. [Pinned macro cases](https://github.com/a2ui-project/a2ui/blob/d63fd4306da7c3ffb0c8d2b5d5ef5d4507605dbe/conformance/agent/macros/macros.yaml)

## SDK performance

The [SDK performance workflow](../.github/workflows/performance.yml) runs Release benchmarks on separate Windows x64 runners for .NET 8 and .NET 11. Each job publishes a JSON report with the revision, runtime, operating system, architecture, processor count and GC mode. Use the reports for the same runtime and runner configuration when comparing revisions.

The benchmark creates a Basic Catalog surface with a column and either 8 or 128 text rows. Core measures decoding and applying 24 single-leaf updates to an existing surface. Agent measures batch compilation of the create message and the same 24 updates, and separately measures the time to emit the create message from a framed response fed in 128-character chunks. The streaming measurement starts at the first chunk, after the parser and renderer state are constructed.

The report gives median time and managed bytes allocated on the calling thread per operation, with two warm-up passes and seven measured passes. Batch and update operations also report UTF-8 bytes and messages per second. For first-message latency, the report covers SDK processing without transport or model delay.

Treat a median latency increase or throughput decrease of 15% or more, or an allocation increase of 10% or more, as a regression to investigate. Confirm it in repeat runs of both revisions on the same otherwise idle machine before drawing a conclusion. Hosted runners vary in speed, so the workflow publishes the measurements without enforcing these thresholds across jobs.


## Typesafe builder

The optional `typesafe_builder_api` feature lets agents author nested Basic Catalog component trees in C# and flatten them into the post-order wire lists required by `updateComponents`. The entry points are `ComponentFlattener.FlattenComponentTree`, `BuilderEnvelopes.Build`, and the v1.0 Basic Catalog types under `A2UI.Agent.Builder.V10.Basic`. The conformance project replays the declarative AST of the pinned suite through these public types.

On .NET 8.0.34 for Windows x64 at upstream revision `d63fd4306da7c3ffb0c8d2b5d5ef5d4507605dbe`, the Release conformance run passes all 11 v1.0 builder cases. Each case compares its output with the golden envelopes and validates the golden through `SurfaceSession`. The trimmed and Native AOT deployment smoke runs include a focused flatten check and produced no new analyser warnings.

## Optional integrations

| Capability | Planned scope |
| --- | --- |
| Optional catalog extensions | Verify declared extension catalogs and their host requirements, starting with MCP and VegaChart v1 as candidates. [#35](https://github.com/bolorundurowb/a2ui-dotnet/issues/35) |
| Renderer framework adapters | Ship separately from the SDKs. Select and verify the first adapter, with Blazor as a candidate. [#36](https://github.com/bolorundurowb/a2ui-dotnet/issues/36) |
| Additional transports | Ship independently of the SDKs. Select and verify the first binding beyond the ASP.NET Core SSE sample, with A2A and AG-UI as candidates. [#37](https://github.com/bolorundurowb/a2ui-dotnet/issues/37) |

## A2UI 0.9.1 compatibility

For a headless legacy renderer, load the peer catalogue with `LegacyCatalog.TryLoad` and apply ordered UTF-8 messages with `LegacySurfaceState.Apply`. Use `LegacyWire.ReadAgentMessage` for envelope validation. These APIs accept `v0.9` and `v0.9.1`.

### A2UI 0.9.1 Agent compatibility

`DirectJson.CompileV091` validates and returns ordered Basic Catalogue envelopes for hosts to send to a legacy renderer. It preserves either schema-accepted wire spelling, `v0.9` or `v0.9.1`. `DirectJson.ParseV091RendererMessage` validates returning action and error envelopes for the host to handle.

All 43 pinned 0.9.1 Basic Catalogue examples compile on .NET 8.0.14. The headless replay passes a `v0.9.1` button example from the .NET Agent to Python Core 0.7.0 and returns the invoked action to the Agent. The examples and replay are separate from the badge. [Headless replay](../tests/Interop/README.md#a2ui-091-agent-replay)

The pinned 0.9.1 inventory has **295 passing, nine excluded, and zero pending or failing**. All 295 applicable cases pass. Agent covers legacy Direct JSON streaming, Express, macro expansion, and the builder. Core covers legacy wire messages, catalogues, binding resolution, and headless state and node tracking.

The legacy streaming scaling case feeds 100 and 400 components in 16-character chunks. On .NET 8.0.14, median times fell from 155.76 and 1,973.72 ms to 53.96 and 138.57 ms. The growth ratio fell from 12.67× to 2.57× against the upstream 8× limit. The stream retains a validated component prefix, validates each growing component independently, and materialises the cumulative wire array when a caller reads it. [Pinned scaling case](https://github.com/a2ui-project/a2ui/blob/d63fd4306da7c3ffb0c8d2b5d5ef5d4507605dbe/conformance/agent/direct_json/scaling.yaml)

The nine exclusions remain in the badge denominator and are recorded individually in the conformance report.

- Five legacy prompt fixtures explicitly set `args.version` to `0.8`. [Pinned prompt fixtures](https://github.com/a2ui-project/a2ui/blob/d63fd4306da7c3ffb0c8d2b5d5ef5d4507605dbe/conformance/agent/legacy/inference_format.yaml#L179-L267)
- Three fixtures send 1.0 wire messages. They cover inline surface creation, a component catalogue mismatch and renderer RPC. [Inline surface fixture](https://github.com/a2ui-project/a2ui/blob/d63fd4306da7c3ffb0c8d2b5d5ef5d4507605dbe/conformance/agent/legacy/streaming_parser.yaml#L3272-L3294) · [Catalogue mismatch fixture](https://github.com/a2ui-project/a2ui/blob/d63fd4306da7c3ffb0c8d2b5d5ef5d4507605dbe/conformance/core/message_processor_v1_0.yaml#L328-L360) · [RPC fixture](https://github.com/a2ui-project/a2ui/blob/d63fd4306da7c3ffb0c8d2b5d5ef5d4507605dbe/conformance/core/rpc_functions.yaml#L440-L468)
- One older streaming fixture expects an unpaired high surrogate in an intermediate text value. The newer pinned legacy fixture expects valid text at that boundary and the full emoji after the next chunk. The stream passes the newer fixture. [Older fixture](https://github.com/a2ui-project/a2ui/blob/d63fd4306da7c3ffb0c8d2b5d5ef5d4507605dbe/conformance/agent/legacy/streaming_parser.yaml#L3105-L3153) · [Newer fixture](https://github.com/a2ui-project/a2ui/blob/d63fd4306da7c3ffb0c8d2b5d5ef5d4507605dbe/conformance/agent/direct_json/response_streaming.yaml#L3366-L3400)

Four pending cases under `agent/legacy/inference_format.yaml` use 1.0. The Direct JSON case supplies a `1.0` input envelope and expects `1.0` output. The Express, Elemental and Atom cases declare a `1.0` catalogue and expect `1.0` output. The inventory classified these cases as legacy based on their directory. The full reports retain all four as pending 1.0 fixtures under a separate profile. They are outside the 0.9.1 badge and the existing stable 1.0 release gate. [Pinned fixtures](https://github.com/a2ui-project/a2ui/blob/d63fd4306da7c3ffb0c8d2b5d5ef5d4507605dbe/conformance/agent/legacy/inference_format.yaml#L311-L453)

## .NET package compatibility

Both SDK packages target `net8.0` and have no third-party library dependencies. `A2UI.Agent` depends on `A2UI.Core`, and the shared package version is independent of the wire version. See the [installation guide](usage/README.md#use-the-local-packages) for NuGet and source-based installation.

Release build and local package smoke verification ran on Windows x64 with SDK 11.0.100. The checks run the Core wire, catalog and session APIs from both packages in clean consumers with roll-forward disabled. The deployment matrix passed eight publish-and-run checks covering each package, both deployment modes, and .NET 8 and .NET 10 on Windows x64. The Agent deployment smoke includes Express prompts, skills, batch parsing and streaming. The deployment workflow runs the same matrix. [Clean deployment commands](../CONTRIBUTING.md#build-and-verify)

| Runtime | Package smoke result | Microsoft servicing as of 22 November 2026 |
| --- | --- | --- |
| .NET 8 | Passed on 8.0.34 | Ended 10 November 2026 |
| .NET 9 | Passed on 9.0.23 | Ended 10 November 2026 |
| .NET 10 | Passed on 10.0.15 | Active LTS |
| .NET 11 | Passed on 11.0.0 | Active STS |

Microsoft tracks servicing independently of package compatibility. [Official .NET support policy](https://dotnet.microsoft.com/en-us/platform/support/policy/dotnet-core)

## Host boundaries verification

Core passed 15 of 18 pinned action cases, including local data mutation and redacted host execution failures. The three excluded action cases use 0.9 syntax. The [host boundary guide](host-boundaries.md) records the configurable limits and host responsibilities.
