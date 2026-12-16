# 从 GrabbySlappy.dll 提取内嵌资源到文件（文件名保留 LogicalName，便于 csproj 通配符声明）
param(
	[string]$Dll = 'D:\Projects\DeepSeek Harness\Final Fantasy XIV\Dalamud Plugins\GrabbySlappy\Dev\_upstream\0.1.1190\pkg\GrabbySlappy.dll',
	[string]$OutDir = 'D:\Projects\DeepSeek Harness\Final Fantasy XIV\Dalamud Plugins\GrabbySlappy\Dev\GrabbySlappy\GrabbySlappy'
)
$ErrorActionPreference = 'Stop'
New-Item -ItemType Directory -Force -Path $OutDir | Out-Null

$fs = [System.IO.File]::OpenRead($Dll)
try {
	$pe = [System.Reflection.PortableExecutable.PEReader]::new($fs)
	$md = [System.Reflection.Metadata.PEReaderExtensions]::GetMetadataReader($pe)
	$n = 0
	foreach ($h in $md.ManifestResources) {
		$res = $md.GetManifestResource($h)
		$name = $md.GetString($res.Name)
		if (-not $name.StartsWith('GrabbySlappy.')) { continue }
		$block = $pe.GetSectionData($res.Offset)
		$content = $block.GetContent(0, $res.Size)
		$bytes = [System.Linq.Enumerable]::ToArray([System.Collections.Generic.IEnumerable[byte]]$content)
		[System.IO.File]::WriteAllBytes((Join-Path $OutDir $name), $bytes)
		$n++
	}
	Write-Host "extracted $n resources -> $OutDir"
}
finally {
	$fs.Dispose()
}
