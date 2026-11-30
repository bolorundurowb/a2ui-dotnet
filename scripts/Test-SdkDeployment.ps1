[CmdletBinding()]
param(
    [ValidateSet('net8.0', 'net10.0')]
    [string]$Framework = 'net8.0',
    [ValidateSet('trimmed', 'aot')]
    [string]$Mode = 'trimmed',
    [string]$RuntimePackSource = 'https://api.nuget.org/v3/index.json'
)

$ErrorActionPreference = 'Stop'
$repository = Split-Path -Parent $PSScriptRoot
# Leave room for the Native AOT runtime library paths used by the Windows linker.
$run = Join-Path $repository "artifacts/deployment-smoke/$([IO.Path]::GetRandomFileName())"
$feed = Join-Path $run 'feed'
$sdkProperties = [xml](Get-Content -Raw -LiteralPath (Join-Path $repository 'src/Directory.Build.props'))
$version = $sdkProperties.Project.PropertyGroup.PackageVersion
$rid = 'win-x64'
$publishProperty = if ($Mode -eq 'aot') { '-p:PublishAot=true' } else { '-p:PublishTrimmed=true' }

function Invoke-DotNet {
    & dotnet @args
    if ($LASTEXITCODE -ne 0) {
        throw "dotnet $($args[0]) failed with exit code $LASTEXITCODE."
    }
}

foreach ($package in 'A2UI.Core', 'A2UI.Agent') {
    $sdkProject = Join-Path $repository "src/$package/$package.csproj"
    Invoke-DotNet pack $sdkProject -c Release -o $feed '-p:ContinuousIntegrationBuild=true' "-p:RestoreSources=$RuntimePackSource"
}

foreach ($package in 'A2UI.Core', 'A2UI.Agent') {
    $consumer = Join-Path $run $package
    New-Item -ItemType Directory -Path $consumer -Force | Out-Null
    foreach ($file in 'DeploymentSmoke.csproj', 'Program.cs') {
        Copy-Item -LiteralPath (Join-Path $repository "tests/DeploymentSmoke/$file") -Destination $consumer
    }
    foreach ($file in 'CoreSmoke.cs', 'AgentSmoke.cs', 'DirectJsonStreamReference.cs', 'DirectJsonStreamDifferential.cs') {
        Copy-Item -LiteralPath (Join-Path $repository "tests/PackageSmoke/$file") -Destination $consumer
    }

    $project = Join-Path $consumer 'DeploymentSmoke.csproj'
    $cache = Join-Path $consumer 'packages'
    $properties = @(
        "-p:SmokePackage=$package"
        "-p:SmokeVersion=$version"
        "-p:SmokeFramework=$Framework"
        '-p:ImportDirectoryBuildProps=false'
        $publishProperty
    )

    # Restore SDK packages only from the local feed. The other source supplies .NET publish packs.
    $config = Join-Path $consumer 'NuGet.Config'
    $runtimeSource = [Security.SecurityElement]::Escape($RuntimePackSource)
    $packageSource = [Security.SecurityElement]::Escape($feed)
    @"
<configuration>
  <packageSources>
    <clear />
    <add key="sdk" value="$packageSource" />
    <add key="runtime" value="$runtimeSource" />
  </packageSources>
  <packageSourceMapping>
    <packageSource key="sdk"><package pattern="A2UI.*" /></packageSource>
    <packageSource key="runtime"><package pattern="*" /></packageSource>
  </packageSourceMapping>
</configuration>
"@ | Set-Content -LiteralPath $config
    # Keep the configured source names for package mapping, even if RestoreSources is set in the environment.
    Invoke-DotNet restore $project @properties -r $rid --configfile $config --packages $cache --no-http-cache '-p:RestoreSources=' '-p:SelfContained=true'

    $published = Join-Path $consumer 'publish'
    Invoke-DotNet publish $project @properties -c Release -r $rid --self-contained --no-restore -o $published
    & (Join-Path $published 'DeploymentSmoke.exe') $Mode
    if ($LASTEXITCODE -ne 0) {
        throw "$Framework $package $Mode consumer exited with code $LASTEXITCODE."
    }
}
