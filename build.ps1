# Builds the SP edition from source/ into dist/, then packs latest.zip (what the release holds).
# Usage:  pwsh -File build.ps1 [-Deploy <plugin folder>]
param(
    [string]$Deploy = ''
)

$ErrorActionPreference = 'Continue'
$env:DOTNET_CLI_UI_LANGUAGE = 'en'

$here   = $PSScriptRoot
$root   = Join-Path $here 'source'
$proj   = Join-Path $root 'GrabbySlappy.csproj'
$log    = Join-Path $here 'build.log'
$errs   = Join-Path $here 'errs.txt'

dotnet build $proj -c Release --nologo -t:Rebuild 2>&1 | Out-File $log -Encoding UTF8

$lines  = [System.IO.File]::ReadAllLines($log)
$rx     = [regex]'(?:source|GrabbySlappy)\\(?:[^\\()]+\\)*(.*\.cs)\((\d+),(\d+)\): (error [A-Z]+\d+: .*)$'
$errList = New-Object System.Collections.Generic.List[object]
foreach ($l in $lines) {
    $m = $rx.Match($l)
    if ($m.Success) {
        $errList.Add([pscustomobject]@{
            File = $m.Groups[1].Value
            Line = [int]$m.Groups[2].Value
            Col  = [int]$m.Groups[3].Value
            Text = $m.Groups[4].Value
        })
    }
}
$errList | ForEach-Object { "{0}({1},{2}): {3}" -f $_.File, $_.Line, $_.Col, $_.Text } |
    Sort-Object -Unique | Out-File $errs -Encoding UTF8

"TOTAL: {0}  UNIQUE: {1}" -f $errList.Count, (Get-Content $errs).Count
Get-Content $errs | ForEach-Object { if ($_ -match '(error [A-Z]+\d+)') { $matches[1] } } |
    Group-Object | Sort-Object Count -Descending | ForEach-Object { "{0,5}  {1}" -f $_.Count, $_.Name }

if ($errList.Count -gt 0) { exit 1 }

# the packaged plugin: dll + manifest + the bundled assemblies kept in source/lib
$out  = Join-Path $root 'bin\Release'
$dist = Join-Path $here 'dist'
if (Test-Path $dist) { Remove-Item $dist -Recurse -Force }
New-Item -ItemType Directory -Path $dist -Force | Out-Null

$files = @('GrabbySlappy.dll', 'GrabbySlappy.deps.json', 'GrabbySlappy.json')
foreach ($f in $files) { Copy-Item (Join-Path $out $f) $dist -Force }
foreach ($f in 'NAudio.Core.dll', 'NAudio.WinMM.dll', 'NAudio.Wasapi.dll', 'NVorbis.dll', 'Newtonsoft.Json.dll', 'Buttplug.dll') {
    Copy-Item (Join-Path $root "lib\$f") $dist -Force -ErrorAction SilentlyContinue
}
"--- dist ---"
Get-ChildItem $dist -File | ForEach-Object { "{0,10}  {1}" -f $_.Length, $_.Name }

# latest.zip: the release asset, packed flat (Dalamud unpacks it straight into the plugin folder)
$zip = Join-Path $here 'latest.zip'
if (Test-Path $zip) { Remove-Item $zip -Force }
Add-Type -AssemblyName System.IO.Compression.FileSystem
[System.IO.Compression.ZipFile]::CreateFromDirectory($dist, $zip, [System.IO.Compression.CompressionLevel]::Optimal, $false)
"--- packed $zip ({0} B) ---" -f (Get-Item $zip).Length

if ($Deploy -ne '') {
    New-Item -ItemType Directory -Path $Deploy -Force | Out-Null
    Get-ChildItem $dist -File | Copy-Item -Destination $Deploy -Force
    "--- deployed to $Deploy ---"
}
