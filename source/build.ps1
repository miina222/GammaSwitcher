param([string]$OutputDirectory = (Split-Path -Parent $PSScriptRoot))
$ErrorActionPreference = 'Stop'
$sourceDirectory = $PSScriptRoot
$appDirectory = [System.IO.Path]::GetFullPath($OutputDirectory)
New-Item -ItemType Directory -Force -Path $appDirectory | Out-Null
$compilerPath = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
if (-not (Test-Path -LiteralPath $compilerPath)) { throw '.NET Framework 4.x C# compiler was not found.' }
& $compilerPath /nologo /target:winexe /platform:x64 /optimize+ /utf8output /warn:4 "/out:$appDirectory\GammaSwitcher.exe" "/win32manifest:$sourceDirectory\app.manifest" /reference:System.dll /reference:System.Core.dll /reference:System.Drawing.dll /reference:System.Windows.Forms.dll /reference:System.Xml.dll "/resource:$sourceDirectory\app.ico,GammaSwitcher.ico" "/win32icon:$sourceDirectory\app.ico" "$sourceDirectory\GammaSwitcher.cs" "$sourceDirectory\PinkUI.cs"
if ($LASTEXITCODE -ne 0) { throw 'Compilation failed.' }
Write-Output "Built $appDirectory\GammaSwitcher.exe"
