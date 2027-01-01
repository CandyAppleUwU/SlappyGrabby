#requires -Version 7.2
<#
.SYNOPSIS
Runs named offline suites on two trusted local Slappy commits with their pinned dependencies.
.EXAMPLE
    .\tests\compare.ps1 bfe720f5 HEAD -Suite PropArms -RecordPoses
.EXAMPLE
    .\tests\compare.ps1 HEAD~1 -Suite Structure,Counts -KeepBuilds
.DESCRIPTION
Runs the code and tests from each commit, ignoring working tree changes except installed assets.
Writes a new directory of logs and exact failure-line differences. -RecordPoses adds PropArms
and saves its full 60 fps recordings. -KeepBuilds leaves the two trees for further offline runs.
Exit 0 means both passed, 1 means a suite failed on either side, 2 means comparison was incomplete.
#>
[CmdletBinding()]
param(
    [Parameter(Mandatory, Position=0)] [string] $Before,
    [Parameter(Position=1)] [string] $After = 'HEAD',
    [ValidatePattern('^[\w.-]+(,[\w.-]+)*$')] [string[]] $Suite = 'PropArms',
    [switch] $RecordPoses,
    [switch] $KeepBuilds,
    [string] $OutDirectory = (Join-Path ([IO.Path]::GetTempPath()) "slappy-compare-$([guid]::NewGuid().ToString('N'))")
)

$ErrorActionPreference = 'Stop'
$PSNativeCommandUseErrorActionPreference = $false
$repo = Split-Path $PSScriptRoot
$suites = @(($Suite -split ',' -replace '^Ape\.skintests$', 'SkinSurface') | Sort-Object -Unique)
if ($RecordPoses -and 'PropArms' -notin $suites) { $suites += 'PropArms' }

function Get-RevisionPins([string] $ref) {
    $commit = git -C $repo rev-parse --verify --end-of-options "$ref^{commit}"
    if ($LASTEXITCODE) { throw "Cannot resolve Slappy revision $ref" }
    $pins = [ordered]@{ Slappy = $commit }
    foreach ($module in 'Ape','Aftertouch') {
        $entry = git -C $repo ls-tree $commit -- $module
        if ($LASTEXITCODE -or $entry -notmatch '^160000 commit ([a-f0-9]+)\s') {
            throw "$ref has no $module submodule pin"
        }
        $pins[$module] = $Matches[1]
    }
    return $pins
}

function Export-Revision($pins, [string] $tree) {
    $archive = Join-Path $out 'revision.zip'
    foreach ($module in $pins.Keys) {
        $part = $module -eq 'Slappy' ? '.' : $module
        $source = Join-Path $repo $part
        git -C $source archive --format=zip -0 -o $archive $pins[$module]
        if ($LASTEXITCODE) { throw "Cannot export $module $($pins[$module]) from $source" }
        [IO.Compression.ZipFile]::ExtractToDirectory($archive, (Join-Path $tree $part))
        Remove-Item -LiteralPath $archive
    }
}

function Copy-ComparisonAssets {
    # Read each asset once for both builds. A file in the commit always wins.
    $formats = @{
        'props' = '.prop'
        'source/HeartUi' = '.png'
        'source/LeashFiles' = '.mdl','.mtrl','.sklb','.tex'
        'source/Sounds' = '.ogg','.wav','.txt'
    }
    foreach ($folder in $formats.Keys) {
        $from = Join-Path $repo $folder
        if (!(Test-Path -LiteralPath $from -PathType Container)) { continue }
        $dirs = foreach ($side in 'before','after') {
            [IO.Directory]::CreateDirectory((Join-Path $out $side $folder))
        }
        foreach ($asset in Get-ChildItem -LiteralPath $from -File) {
            if ($asset.Extension -notin $formats[$folder]) { continue }
            $bytes = [IO.File]::ReadAllBytes($asset.FullName)
            foreach ($dir in $dirs) {
                $path = Join-Path $dir.FullName $asset.Name
                if (![IO.File]::Exists($path)) { [IO.File]::WriteAllBytes($path, $bytes) }
            }
        }
    }
}

function Invoke-Revision([string] $side, $pins) {
    $tree = Join-Path $out $side
    $log = Join-Path $out "$side.log"
    Write-Host "$side $($pins.Slappy)"
    Push-Location -LiteralPath $tree
    try {
        & pwsh -NoProfile -File ./tests/run.ps1 -Only ($suites -join ',') -AtOnce 1 2>&1 |
            ForEach-Object { "$_" } | Tee-Object -LiteralPath $log | Out-Host
        $code = $LASTEXITCODE
        $lines = @(Get-Content -LiteralPath $log)
        $failed = @($lines -match '^FAILED\s+[^,]+,').Count
        $count = $suites.Count
        $footer = $failed ? "$failed of $count suites failed" : "all $count suites passed"
        if ($code -ne [int]($failed -gt 0) -or $lines[-1] -ne $footer -or $lines -match "^MISSING .*Can't be trusted") {
            throw "$side did not produce a complete, trustworthy run. See $log"
        }
        $name = $null
        $failures = @(foreach ($line in $lines) {
            if ($line -match '^FAILED\s+([^,]+),') { $name = $Matches[1]; "Suite $name" }
            elseif ($line -match '^ok\s+') { $name = $null }
            elseif ($name -and $line -match '^\s+\S') { "$name $($line.Trim())" }
        })
        if ($RecordPoses) {
            $capture = Join-Path $out "$side.bin"
            $recordLog = Join-Path $out "$side-record.log"
            $dll = Join-Path $tree 'source/bin/Debug/GrabbySlappy.dll'
            & dotnet run --no-build --project tests/PropArms -- record $dll $capture 60 2>&1 |
                ForEach-Object { "$_" } | Out-File -LiteralPath $recordLog
            if ($LASTEXITCODE -or !(Test-Path -LiteralPath $capture) -or !(Get-Item -LiteralPath $capture).Length -or
                (Select-String -LiteralPath $recordLog -Pattern '^\s*FAIL\b' -Quiet)) {
                throw "$side pose recording failed. See $recordLog"
            }
        }
        return [pscustomobject]@{ Exit = $code; Failures = $failures }
    } finally { Pop-Location }
}

try {
    $pins = [ordered]@{ before = Get-RevisionPins $Before; after = Get-RevisionPins $After }
    $out = (New-Item -ItemType Directory -Path $OutDirectory).FullName
    Write-Host "Results in $out"
    $pins | ConvertTo-Json | Set-Content -LiteralPath (Join-Path $out 'revisions.json')
    try {
        foreach ($side in $pins.Keys) { Export-Revision $pins[$side] (Join-Path $out $side) }
        Copy-ComparisonAssets
        $old = Invoke-Revision before $pins.before
        $new = Invoke-Revision after $pins.after
        $labels = @{ '==' = 'both'; '<=' = 'before only'; '=>' = 'after only' }
        $diff = @(Compare-Object $old.Failures $new.Failures -IncludeEqual -CaseSensitive)
        $summary = @(
            "Suites $($suites -join ', ')"
            "Exit codes before $($old.Exit), after $($new.Exit)"
            foreach ($d in $diff) { "[$($labels[$d.SideIndicator])] $($d.InputObject)" }
        )
        $summary | Set-Content -LiteralPath (Join-Path $out 'comparison.txt')
        $summary | Where-Object { $_ -notmatch '^\[both\] ' } | Out-Host
        Write-Host "Results in $out"
    } finally {
        if (!$KeepBuilds) {
            foreach ($part in 'before','after','revision.zip') {
                $path = Join-Path $out $part
                if (!(Test-Path -LiteralPath $path)) { continue }
                $item = Get-Item -LiteralPath $path -Force
                if ((Resolve-Path -LiteralPath $path).ProviderPath -ne $path -or
                    ($item.Attributes -band [IO.FileAttributes]::ReparsePoint)) {
                    throw "Unexpected comparison path $path"
                }
                Remove-Item -LiteralPath $path -Recurse -Force
            }
        }
    }
    exit [int]($old.Exit -or $new.Exit)
} catch {
    [Console]::Error.WriteLine($_)
    exit 2
}
