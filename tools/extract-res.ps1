# Pulls the embedded resources (sounds / leash models / UI icons) out of a shipped
# GrabbySlappy.dll so they can be re-declared by source/GrabbySlappy.csproj.
#
# The names in the assembly are the LogicalNames the plugin loads at runtime, so they are
# written out verbatim:  GrabbySlappy.Sounds.moan_deep.ogg, GrabbySlappy.Leash.m8146b0001.mdl, ...
#
# Mono.Cecil is needed (the BCL cannot hand out embedded-resource sizes reliably):
#   dotnet add package Mono.Cecil     # or download the nupkg and point -CecilPath at it
#
# Usage:
#   pwsh -File tools\extract-res.ps1 -Dll <path\to\GrabbySlappy.dll> -OutDir source
param(
    [Parameter(Mandatory = $true)][string]$Dll,
    [Parameter(Mandatory = $true)][string]$OutDir,
    [string]$CecilPath = ''
)

$ErrorActionPreference = 'Stop'

if ($CecilPath -eq '') {
    $candidates = @(
        (Join-Path $PSScriptRoot 'Mono.Cecil.dll'),
        (Join-Path $PSScriptRoot 'cecil\Mono.Cecil.dll')
    )
    $CecilPath = $candidates | Where-Object { Test-Path $_ } | Select-Object -First 1
    if (-not $CecilPath) {
        throw 'Mono.Cecil.dll not found - pass -CecilPath or drop it next to this script.'
    }
}

Add-Type -Path $CecilPath
New-Item -ItemType Directory -Force -Path $OutDir | Out-Null

$asm = [Mono.Cecil.AssemblyDefinition]::ReadAssembly($Dll)
try {
    $n = 0
    $bytes = 0
    foreach ($r in $asm.MainModule.Resources) {
        if ($r -isnot [Mono.Cecil.EmbeddedResource]) { continue }
        $name = $r.Name
        if (-not $name.StartsWith('GrabbySlappy.')) { continue }
        $path = Join-Path $OutDir $name
        $in = $r.GetResourceStream()
        $fs = [System.IO.File]::Create($path)
        try { $in.CopyTo($fs) } finally { $fs.Dispose(); $in.Dispose() }
        $n++
        $bytes += (Get-Item $path).Length
    }
    "extracted $n resources, $bytes bytes -> $OutDir"
}
finally {
    $asm.Dispose()
}
