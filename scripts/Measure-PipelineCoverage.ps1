[CmdletBinding(DefaultParameterSetName = 'Measure')]
param(
    [Parameter(Mandatory)]
    [string] $Reference,
    [Parameter(Mandatory, ParameterSetName = 'Freeze')]
    [string[]] $DiscoveryLogs,
    [Parameter(Mandatory, ParameterSetName = 'Measure')]
    [string[]] $DirectXLogs,
    [Parameter(ParameterSetName = 'Measure')]
    [string[]] $VulkanLogs,
    [Parameter(ParameterSetName = 'Measure')]
    [string] $Segments
)

$ErrorActionPreference = 'Stop'
$Invariant = [System.Globalization.CultureInfo]::InvariantCulture

function Read-Audit([string[]] $Logs, [string] $Backend) {
    $result = @{
        Requested = [System.Collections.Generic.HashSet[string]]::new()
        Completed = [System.Collections.Generic.HashSet[string]]::new()
        Failed = @{}
        Unsupported = @{}
    }
    foreach ($log in $Logs) {
        $head = Get-Content -LiteralPath $log -TotalCount 1
        if ($Backend -and $head -notmatch ('\bbackend=' + $Backend + '(;|$)')) {
            throw "Expected a $Backend launcher log: $log"
        }
        $found = $false
        foreach ($line in [System.IO.File]::ReadLines((Resolve-Path -LiteralPath $log).ProviderPath)) {
            if ($line -match 'pipeline-audit (requested|completed|failed) ([0-9a-f]{32})(?: (.*))?$') {
                $found = $true
                $kind, $id, $detail = $Matches[1], $Matches[2], $Matches[3]
                switch ($kind) {
                    'requested' { $null = $result.Requested.Add($id) }
                    'completed' { $null = $result.Completed.Add($id) }
                    'failed'    { $result.Failed[$id] = $detail }
                }
            }
            if ($line -match 'a pipeline creation method that is not implemented.*?slot=(0x[0-9a-f]+)') {
                $result.Unsupported[$Matches[1]] = $true
            }
        }
        if (!$found) { throw "No pipeline audit events in $log. Enable Pipeline audit before playing." }
    }
    $result
}

if ($PSCmdlet.ParameterSetName -eq 'Freeze') {
    $audit = Read-Audit $DiscoveryLogs ''
    if ($audit.Requested.Count -eq 0) { throw 'No requested pipelines found.' }
    $audit.Requested | Sort-Object | Out-File -LiteralPath $Reference -Encoding ascii -NoClobber
    Write-Output ("Frozen reference: {0} pipelines" -f $audit.Requested.Count)
    return
}

$ids = @(Get-Content -LiteralPath $Reference | Sort-Object -Unique)
if ($ids.Count -eq 0 -or @($ids | Where-Object { $_ -notmatch '^[0-9a-f]{32}$' }).Count) {
    throw "The reference must contain one pipeline ID per line: $Reference"
}
$d3d12 = Read-Audit $DirectXLogs 'd3d12'
$vulkan = if ($VulkanLogs) { Read-Audit $VulkanLogs 'vulkan' }

function Measure-Coverage([hashtable] $Audit) {
    $missing = @(
        foreach ($id in $ids) {
            if ($Audit.Completed.Contains($id)) { continue }
            $reason = if ($Audit.Failed.ContainsKey($id)) { $Audit.Failed[$id] }
                      elseif ($Audit.Requested.Contains($id)) { 'requested without confirmed completion' }
                      else { 'not observed in these runs' }
            [pscustomobject]@{ Pipeline = $id; Reason = $reason }
        }
    )
    $completed = $ids.Count - $missing.Count
    [pscustomobject]@{
        Completed = $completed
        Total = $ids.Count
        Percent = [math]::Round(100 * $completed / $ids.Count, 3)
        Meets90Percent = (10 * $completed -ge 9 * $ids.Count)
        UnsupportedCreationSlots = @($Audit.Unsupported.Keys | Sort-Object)
        Missing = $missing
    }
}

function Measure-Segment($Segment) {
    $from = [DateTimeOffset]::Parse($Segment.Start, $Invariant)
    $end = [DateTimeOffset]::Parse($Segment.End, $Invariant)
    if ($end -le $from) { throw "Invalid time window: $($Segment.Name)" }
    $frames = [System.Collections.Generic.List[double]]::new()
    foreach ($line in [System.IO.File]::ReadLines((Resolve-Path -LiteralPath $Segment.Log).ProviderPath)) {
        if ($line -notmatch '^(?:\x1B\[[0-9;]*m)*(\S+?Z).*frame-audit \[([^\]]+)\]') { continue }
        $at = [DateTimeOffset]::Parse($Matches[1], $Invariant)
        $samples = @($Matches[2] -split ', ' | ForEach-Object { [double]::Parse($_, $Invariant) })
        for ($i = $samples.Count - 1; $i -ge 0; $i--) {
            $frameMs = $samples[$i]
            if ($at -ge $from -and $at -lt $end) { $frames.Add($frameMs) }
            $at = $at.AddMilliseconds(-$frameMs)
        }
    }
    if (!$frames.Count) { throw "No recorded frame intervals in $($Segment.Name)" }
    $sum = ($frames | Measure-Object -Sum).Sum
    $fps = $frames.Count * 1000 / $sum
    $frames.Sort()
    $p95 = $frames[[int][math]::Ceiling($frames.Count * 0.95) - 1]
    [pscustomobject]@{
        Name = $Segment.Name
        Frames = $frames.Count
        Seconds = [math]::Round($sum / 1000, 3)
        AverageFps = [math]::Round($fps, 3)
        P95Ms = [math]::Round($p95, 3)
        Above50Ms = @($frames | Where-Object { $_ -gt 50 }).Count
        Above100Ms = @($frames | Where-Object { $_ -gt 100 }).Count
        MeetsTarget = ($fps -ge 29.5 -and $p95 -le 40)
    }
}

[pscustomobject]@{
    DirectX12 = Measure-Coverage $d3d12
    Vulkan = if ($vulkan) { Measure-Coverage $vulkan }
    Segments = if ($Segments) {
        @(Get-Content -LiteralPath $Segments -Raw | ConvertFrom-Json | ForEach-Object { Measure-Segment $_ })
    } else { @() }
} | ConvertTo-Json -Depth 6
