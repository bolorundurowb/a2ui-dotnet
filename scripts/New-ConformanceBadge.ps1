[CmdletBinding()]
param(
    [Parameter(Mandatory)][string]$CorrectnessReport,
    [Parameter(Mandatory)][string]$ScalingReport,
    [Parameter(Mandatory)][string]$OutputPath,
    [Parameter(Mandatory)][ValidateSet('1.0', '0.9.1', 'experimental')][string]$ConformanceProfile,
    [switch]$RequireReleasePass
)

$ErrorActionPreference = 'Stop'
$correctness = Get-Content -Raw -LiteralPath $CorrectnessReport | ConvertFrom-Json
$scaling = Get-Content -Raw -LiteralPath $ScalingReport | ConvertFrom-Json
$inventoryTotal = $correctness.results.Count
if ($correctness.scaling -ne $false -or $scaling.scaling -ne $true -or
    !$correctness.revision -or $correctness.revision -cne $scaling.revision -or
    $inventoryTotal -eq 0 -or $inventoryTotal -ne $scaling.results.Count) {
    throw 'Expected correctness and scaling reports for the same upstream inventory.'
}

if ($RequireReleasePass) {
    if ($ConformanceProfile -ne '1.0') {
        throw 'The stable release gate applies only to the A2UI 1.0 profile.'
    }

    if ($correctness.inventoryVersion -ne 2 -or $scaling.inventoryVersion -ne 2) {
        throw 'Regenerate both reports with the current conformance runner before checking release readiness.'
    }

    $baselinePath = Join-Path $PSScriptRoot '../upstream/a2ui-baseline.json'
    $baseline = Get-Content -Raw -LiteralPath $baselinePath | ConvertFrom-Json
    if ($correctness.revision -cne $baseline.revision) {
        throw 'The conformance reports do not use the pinned upstream revision.'
    }
}

$passed = 0
$failed = 0
$pending = 0
$excluded = 0
$total = 0
for ($index = 0; $index -lt $inventoryTotal; $index++) {
    $case = $correctness.results[$index]
    $timingCase = $scaling.results[$index]
    if ($case.suite -cne $timingCase.suite -or $case.file -cne $timingCase.file -or $case.id -cne $timingCase.id) {
        throw "Conformance inventories differ at row $index."
    }

    if ($case.profile -cne $timingCase.profile) {
        throw "Conformance profiles differ at row $index."
    }
    if ($case.profile -cne $ConformanceProfile) { continue }

    if ($RequireReleasePass) {
        $correctnessSkipped = $case.status -eq 'excluded' -and $case.reason -ceq 'Run mode excludes this case.'
        $scalingSkipped = $timingCase.status -eq 'excluded' -and $timingCase.reason -ceq 'Run mode excludes this case.'
        if ($correctnessSkipped -eq $scalingSkipped) {
            throw "Expected exactly one run mode to apply to $($case.file) / $($case.id)."
        }

        $applicable = if ($correctnessSkipped) { $timingCase } else { $case }
        if ($applicable.status -notin 'pass', 'fail', 'pending', 'excluded' -or
            ($applicable.status -eq 'excluded' -and [string]::IsNullOrWhiteSpace($applicable.reason))) {
            throw "Missing result or exclusion reason for $($case.file) / $($case.id)."
        }
    }

    if ($case.status -eq 'fail' -or $timingCase.status -eq 'fail') {
        $failed++
    } elseif ($case.status -eq 'pending' -or $timingCase.status -eq 'pending') {
        $pending++
    } elseif ($case.status -eq 'pass' -or $timingCase.status -eq 'pass') {
        $passed++
    } else {
        $excluded++
    }
    $total++
}

if ($total -eq 0) { throw "No conformance cases were assigned to profile $ConformanceProfile." }
$passRate = 100.0 * $passed / $total
$color = if ($passRate -lt 50) {
    '#a4262c'
} elseif ($passRate -lt 80) {
    '#8a5a00'
} elseif ($passRate -lt 90) {
    '#596b16'
} elseif ($passRate -lt 100) {
    '#2b6b4a'
} else {
    '#237438'
}
$message = "$passed / $total passing"
$label = switch ($ConformanceProfile) {
    '1.0' { 'A2UI 1.0 conformance' }
    '0.9.1' { 'A2UI 0.9.1 conformance' }
    'experimental' { 'experimental conformance' }
}
$labelWidth = 10 + 7 * $label.Length
$messageWidth = 12 + 7 * $message.Length
$width = $labelWidth + $messageWidth
$messageCenter = $labelWidth + [int]($messageWidth / 2)
$labelCenter = [int]($labelWidth / 2)
@"
<svg xmlns="http://www.w3.org/2000/svg" width="$width" height="20" role="img" aria-labelledby="title">
  <title id="title">$label $message, $excluded excluded</title>
  <rect width="$width" height="20" rx="3" fill="$color"/>
  <path d="M3 0H$labelWidth V20H3a3 3 0 0 1-3-3V3a3 3 0 0 1 3-3Z" fill="#444"/>
  <g fill="#fff" font-family="Verdana, sans-serif" font-size="11" text-anchor="middle">
    <text x="$labelCenter" y="14">$label</text>
    <text x="$messageCenter" y="14">$message</text>
  </g>
</svg>
"@ | Set-Content -LiteralPath $OutputPath -Encoding utf8

"${ConformanceProfile}: $passed of $total cases passed, $failed failed, $pending pending, $excluded excluded."
if ($RequireReleasePass -and ($failed -gt 0 -or $pending -gt 0)) {
    throw "Release conformance requires all applicable cases to pass. Resolve $failed failures and $pending pending cases."
}
