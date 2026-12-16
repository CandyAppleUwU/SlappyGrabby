# 用 Mono.Cecil 提取 GrabbySlappy.dll 的内嵌资源（文件名 = 资源 LogicalName）
param(
	[string]$Dll = 'D:\Projects\DeepSeek Harness\Final Fantasy XIV\Dalamud Plugins\GrabbySlappy\Dev\_upstream\0.1.1190\pkg\GrabbySlappy.dll',
	[string]$OutDir = 'D:\Projects\DeepSeek Harness\Final Fantasy XIV\Dalamud Plugins\GrabbySlappy\Dev\_extract1190'
)
$ErrorActionPreference = 'Stop'
Add-Type -Path 'D:\Projects\DeepSeek Harness\Final Fantasy XIV\Dalamud Plugins\GrabbySlappy\Dev\_tools\cecil\Mono.Cecil.dll'
New-Item -ItemType Directory -Force -Path $OutDir | Out-Null

$asm = [Mono.Cecil.AssemblyDefinition]::ReadAssembly($Dll)
try {
	$n = 0; $bytes = 0
	foreach ($r in $asm.MainModule.Resources) {
		if ($r -isnot [Mono.Cecil.EmbeddedResource]) { continue }
		$name = $r.Name
		if (-not $name.StartsWith('GrabbySlappy.')) { continue }
		$path = Join-Path $OutDir $name
		$in = $r.GetResourceStream()
		$fs = [System.IO.File]::Create($path)
		try { $in.CopyTo($fs) } finally { $fs.Dispose(); $in.Dispose() }
		$n++; $bytes += (Get-Item $path).Length
	}
	Write-Host "extracted $n resources, $bytes bytes -> $OutDir"
}
finally { $asm.Dispose() }
