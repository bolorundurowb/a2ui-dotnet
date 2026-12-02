# Contributing to A2UI for .NET

Start with the [implementation plan](A2UI-DOTNET-PLAN.md) and [stable release profile](docs/compatibility.md). For a proposed design change, name the decision it affects, describe the consumer that needs it, and include any upstream evidence or small experiment that can settle it.

## Reporting interoperability problems

Include the A2UI protocol version, catalog ID, SDK revisions or releases, and any involved renderer or transport. Share a minimal sequence of messages with synthetic data and explain the expected and observed outcomes. Include the target framework and OS for .NET runtime or publish issues.

## Submitting changes

Keep each pull request focused. Describe the behavior it changes and the checks you ran. For protocol work, cite the corresponding upstream schema, specification text, or conformance fixture. If you import upstream material, include its source revision and preserve the applicable licenses and notices.

Use `master` as the default PR base. Agent branch names, commit subjects and PR conventions are documented in [AGENTS.md](AGENTS.md#git-conventions-for-agents).

New SDK library dependencies must be MIT-licensed, including their transitive library dependencies. For a performance change, include reproducible measurements and the runtime used.

## Build and verify

Build the solution from the repository root with the .NET 10 SDK or later and the .NET 8 targeting pack installed. For the full package smoke matrix, use the .NET 11 SDK, the .NET 8 through 11 targeting packs and runtimes, and PowerShell 7.

```powershell
dotnet build A2UI.slnx -c Release
./scripts/Test-SdkPackages.ps1
```

The smoke script packs both SDKs in Release into a fresh local feed. It checks the NuGet metadata, licences and upstream notices, XML documentation, portable symbols, and Source Link mapping to the Git commit. It restores each package in a clean consumer for every runtime, checks the restored dependency graph, and publishes and runs each framework-dependent app. Agent consumers reference Agent alone and restore the matching Core package. The outputs are under `artifacts/package-smoke/`. The SDK projects use a fixed NuGet archive timestamp so clean rebuilds from the same commit and toolchain produce identical packages.

The package job also compiles and runs the C# examples extracted directly from the [SDK usage guide](docs/usage/README.md). Each example restores only from the temporary package feed. Keep the three examples self-contained when updating the guide.

The deployment job publishes and runs clean Windows x64 consumers on .NET 8 and .NET 10. Each run restores Core and Agent in separate consumers from a fresh local feed. The Agent consumer obtains Core as a transitive dependency. Publish analysis roots the SDK assemblies and treats warnings as errors. Native AOT requires the Visual Studio C++ toolchain and Windows SDK.

```powershell
foreach ($framework in 'net8.0', 'net10.0') {
    ./scripts/Test-SdkDeployment.ps1 -Framework $framework -Mode trimmed
    ./scripts/Test-SdkDeployment.ps1 -Framework $framework -Mode aot
}
```

The deployment outputs are under `artifacts/deployment-smoke/`. Use `-RuntimePackSource` to supply a local NuGet feed containing the required .NET publish packs for an offline run.

To replay the cross-language appointment flow against clean SDK packages,
install the pinned Python peers and run `./scripts/Test-SdkPackages.ps1 -InteropPython python`.
See the [interoperability guide](tests/Interop/README.md) for setup and transcript details.

The shared `PackageVersion` in `src/Directory.Build.props` sets the NuGet package version for both SDKs. Supported A2UI wire versions are recorded separately in the [compatibility matrix](docs/compatibility.md).

To publish a GitHub release, push a tag that exactly matches `PackageVersion`, for example `0.1.0-preview.0` or `2.3.4`. The workflow rejects mismatches before building. Versions with a SemVer prerelease suffix publish as prereleases. Versions without a suffix publish as the latest release. Release notes draw on pull requests and commits since the most recently published GitHub release, including prereleases. Each release includes the `.nupkg` and `.snupkg` for both SDKs. Stable tags also require pinned conformance, clean package smoke and trimmed and Native AOT deployment checks before the GitHub release. NuGet.org publication is a separate step.

When intentionally changing the SDK API, regenerate the signature snapshots from the package consumer and review their diff alongside the source changes.

```powershell
./scripts/Test-SdkPackages.ps1 -UpdatePublicApi
```

The snapshots in `tests/PublicApi/` record public and protected signatures from the packaged assemblies on .NET 11. The regular smoke run compares the generated signatures with the checked-in files. The [upstream guide](upstream/README.md) covers fixture provenance and refreshes.

## ASP.NET Core SSE sample

Run the backpressure smoke check from the repository root, then launch the
sample on loopback. Run the HTTP smoke script from a second terminal while the
server is running.

```powershell
dotnet run --project tests/AspNetCoreSseSmoke -c Release
dotnet run --project samples/AspNetCoreSse -c Release -- --urls http://127.0.0.1:5080
./samples/AspNetCoreSse/Test-Sample.ps1
```

See the [SSE sample guide](samples/AspNetCoreSse/README.md) for the framing,
metadata and reconnect contract.

## Pinned conformance and schema comparison

Run the correctness and scaling inventory separately. The JSON reports include
the upstream revision, case IDs, protocol versions when supplied by the suite,
and a status and reason for each case. The scaling run times the two pinned Core
progressive processor workloads through the UTF-8 codec and session. Run it
on an otherwise idle machine. The reports mark applicable cases awaiting a
feature or test adapter as pending and name the owning issue. Unclassified
cases fail the run. Exclusions give a specific reason, such as a legacy
protocol version or an upstream fixture disagreement.

```powershell
$assets = ./scripts/Get-UpstreamBaseline.ps1
dotnet run --project tests/Conformance -c Release -- $assets artifacts/conformance.json
dotnet run --project tests/Conformance -c Release -- $assets artifacts/conformance-scaling.json --scaling
dotnet run --project tests/SchemaComparison -c Release -- $assets
```

When refreshing the pinned assets, follow the [upstream refresh procedure](upstream/README.md#fetch-and-refresh), rerun both inventories and update the verification results and exclusions in [compatibility.md](docs/compatibility.md).

See the [schema profile and comparison](docs/schema-validation.md) for the
measured workload and current limits.

To verify the two Core scaling thresholds across runtimes on an otherwise idle
Windows host, build once and run each runtime separately. The verification
script saves the medians, full case report, and five CPU samples before and
after each run. Treat the host as idle when the median of each set of samples is
at most 10%. Run again if background work raises either median.

```powershell
$assets = ./scripts/Get-UpstreamBaseline.ps1
dotnet build tests/Conformance -c Release
./scripts/Measure-CoreScaling.ps1 -Runtime 8.0.34 -Assets $assets -OutputDirectory artifacts/core-scaling/8
./scripts/Measure-CoreScaling.ps1 -Runtime 11.0.0 -Assets $assets -OutputDirectory artifacts/core-scaling/11
```

The [Core scaling verification workflow](.github/workflows/core-scaling.yml)
runs the same commands on separate hosted runners. The script checks the two
progressive Core cases and the explicit exclusion of the case that requires
disabling topology validation. The report retains the Agent results, including
the Direct JSON streaming cases. See the [recorded streaming measurements](docs/compatibility.md#direct-json-streaming-performance).

The Express peer check compares all 43 Basic Catalog examples with Python.
It requires Python 3.10 or newer and uses the pinned peer SDK versions in
`upstream/a2ui-baseline.json`. The regular .NET conformance run needs no Python.

```powershell
$assets = ./scripts/Get-UpstreamBaseline.ps1
python -m venv artifacts/express-peer
$peer = './artifacts/express-peer/Scripts/python.exe'
& $peer -m pip install a2ui-agent-sdk==0.12.0 a2ui-core==0.7.0
dotnet run --project tests/Conformance -c Release -- $assets artifacts/express-peer.json --express-peer
& $peer scripts/Test-ExpressPeer.py $assets artifacts/express-peer.json
```

To repeat against the pinned Agent source using the same Python dependencies,
run the following in the same PowerShell session. The fetched Git objects are
in the sibling `source` directory returned by the baseline script.

```powershell
$run = Split-Path $assets
$archive = Join-Path $run 'python-agent.tar'
git -C (Join-Path $run 'source') archive --format=tar --output=$archive FETCH_HEAD python/a2ui_agent/src
tar -xf $archive -C $run
$previousPythonPath = $env:PYTHONPATH
try {
    $env:PYTHONPATH = Join-Path $run 'python/a2ui_agent/src'
    & $peer scripts/Test-ExpressPeer.py $assets artifacts/express-peer.json
} finally {
    $env:PYTHONPATH = $previousPythonPath
}
```

The conformance workflow uploads the case reports and three profile badges.
Each badge counts cases assigned to that profile once across correctness and
scaling. Exclusions remain in the denominator and are not counted as passing.
The profiles are A2UI 1.0, A2UI 0.9.1 (including its accepted `v0.9` wire
version), and the experimental Atom/Elemental formats. When a change affects
conformance counts, refresh the corresponding badge SVGs in the same PR. To
regenerate them locally from the reports above, run:

```powershell
./scripts/New-ConformanceBadge.ps1 artifacts/conformance.json artifacts/conformance-scaling.json docs/conformance-1.0-badge.svg -ConformanceProfile 1.0
./scripts/New-ConformanceBadge.ps1 artifacts/conformance.json artifacts/conformance-scaling.json docs/conformance-0.9.1-badge.svg -ConformanceProfile 0.9.1
./scripts/New-ConformanceBadge.ps1 artifacts/conformance.json artifacts/conformance-scaling.json docs/conformance-experimental-badge.svg -ConformanceProfile experimental
```

Before publishing a stable release, check both reports against the pinned
revision. The release check requires every applicable case to pass and rejects
pending features and timing failures. The ordinary CI report keeps these
results visible while the remaining stable features are in development.

```powershell
./scripts/New-ConformanceBadge.ps1 artifacts/conformance.json artifacts/conformance-scaling.json artifacts/conformance-1.0-badge.svg -ConformanceProfile 1.0 -RequireReleasePass
```

To verify Express streaming parity, use the upstream conformance harness from
the same revision as the fixtures. The two harnesses check the same per-chunk
expectations for ordered text and messages, progressive updates, block state,
and error categories. The commands below reuse the Python environment above.
Run the Python test once with the released Agent and once with the pinned Agent
source on `PYTHONPATH`.

```powershell
$revision = (Get-Content upstream/a2ui-baseline.json -Raw | ConvertFrom-Json).revision
$upstream = 'artifacts/express-stream-upstream'
git clone https://github.com/a2ui-project/a2ui.git $upstream
git -C $upstream checkout --detach $revision
& $peer -m pip install pytest
dotnet run --project tests/Conformance -c Release -- $upstream artifacts/conformance.json

$suite = Join-Path $upstream 'python/a2ui_agent/tests/conformance/test_conformance.py'
$filter = 'test_response_streaming_conformance and test_express_stream and v1.0'
& $peer -m pytest -q $suite -k $filter
$previousPythonPath = $env:PYTHONPATH
try {
    $env:PYTHONPATH = Join-Path $upstream 'python/a2ui_agent/src'
    & $peer -m pytest -q $suite -k $filter
} finally {
    $env:PYTHONPATH = $previousPythonPath
}
```

## SDK performance baseline

Run the benchmark in Release on an otherwise idle machine. Select installed runtime versions with `dotnet --list-runtimes`. Run each runtime in its own process.

```powershell
dotnet build tests/Performance -c Release
$revision = git rev-parse HEAD
dotnet --fx-version 8.0.34 tests/Performance/bin/Release/net8.0/Performance.dll artifacts/performance-8.json $revision
dotnet --fx-version 11.0.0 tests/Performance/bin/Release/net8.0/Performance.dll artifacts/performance-11.json $revision
```

See the [benchmark workloads and regression thresholds](docs/compatibility.md#sdk-performance).


## Trimming and Native AOT

Both SDKs run trim and AOT analysis. Prefer source-generated `System.Text.Json` metadata and explicit registration of catalog and host types. If reflection needs to access members of a caller-supplied type, use `DynamicallyAccessedMembers` with the smallest required member set. Use `RequiresUnreferencedCode` or `RequiresDynamicCode` at an API boundary when an operation cannot satisfy the corresponding deployment mode. Preserve annotations when forwarding types and investigate warnings before using a suppression. [Microsoft trimming guidance](https://learn.microsoft.com/en-us/dotnet/core/deploying/trimming/prepare-libraries-for-trimming)

The deployment smoke project roots both SDK assemblies so publish analysis covers their code as it lands. Run both modes for your host RID. This Windows x64 example requires the Visual Studio Desktop development with C++ workload for Native AOT.

```powershell
dotnet publish tests/DeploymentSmoke -c Release -r win-x64 --self-contained -p:PublishTrimmed=true -o artifacts/deployment-smoke/trimmed
./artifacts/deployment-smoke/trimmed/DeploymentSmoke.exe trimmed
dotnet publish tests/DeploymentSmoke -c Release -r win-x64 -p:PublishAot=true -o artifacts/deployment-smoke/aot
./artifacts/deployment-smoke/aot/DeploymentSmoke.exe aot
```

## Documentation website

The Next.js site in `website/` reads the repository Markdown guides directly. Edit those guides to update the site and the C# XML comments to update the DocFX reference. Document public SDK types, members, enum values and parameters. The SDK build treats missing public XML comments as errors. Use Node.js 24 and the pnpm version in `website/package.json`.

```sh
cd website
pnpm install --frozen-lockfile
pnpm dev
```

The dev server previews the guides. Run the following from the repository root after installing the website dependencies. The DocFX build needs the .NET 10 SDK and the .NET 8 targeting pack. The Next.js build fetches its fonts from Google Fonts.

```sh
pnpm --dir website build
dotnet build src/A2UI.Agent -c Release
dotnet tool restore
dotnet docfx website/api-reference/docfx.json --warningsAsErrors
```

The build exports to `website/out/`. Serve it at `/a2ui-dotnet/` to preview the deployment URLs. The Documentation workflow builds pull requests and publishes from `master` once the repository's Pages source is set to **GitHub Actions**.
