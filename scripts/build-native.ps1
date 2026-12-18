$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$cscCandidates = @(
  'C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe',
  'C:\Windows\Microsoft.NET\Framework\v4.0.30319\csc.exe'
)
$csc = $cscCandidates | Where-Object { Test-Path $_ } | Select-Object -First 1
if (-not $csc) { throw 'C# compiler (csc.exe, .NET Framework 4.x) is required to build the native companion.' }
$sourceDir = Join-Path $root 'native'
$outDir = Join-Path $root 'bin\win-x64'
New-Item -ItemType Directory -Force -Path $outDir | Out-Null
$sources = Get-ChildItem -Path $sourceDir -Filter '*.cs' | Sort-Object Name | ForEach-Object { $_.FullName }
$outExe = Join-Path $outDir 'dsh-screenshot-helper.exe'
$references = @(
  'System.dll',
  'System.Core.dll',
  'System.Drawing.dll',
  'System.Windows.Forms.dll',
  'System.Web.Extensions.dll'
)
$arguments = @('/nologo', '/target:winexe', '/optimize+', '/utf8output', '/codepage:65001', '/out:' + $outExe)
foreach ($reference in $references) { $arguments += '/r:' + $reference }
$arguments += $sources
& $csc @arguments
if ($LASTEXITCODE -ne 0) { throw "Native build failed with exit code $LASTEXITCODE" }
Write-Host "Built $outExe ($((Get-Item $outExe).Length) bytes)"
