# Regenerates demo-data/policies/* from demo-data/source/*.md using tools/DemoDocGen.
# Usage:  powershell -ExecutionPolicy Bypass -File D:\HrAssistant\demo-data\generate.ps1
$ErrorActionPreference = "Stop"
$root = Split-Path -Parent $PSScriptRoot
. (Join-Path $root "env.ps1")

$demoData = $PSScriptRoot
$project = Join-Path $root "tools\DemoDocGen\DemoDocGen.csproj"

Write-Host "Building DemoDocGen..."
dotnet build $project -c Release --nologo -v quiet
if ($LASTEXITCODE -ne 0) { throw "Build failed." }

Write-Host "Generating demo documents into $demoData\policies ..."
dotnet run --project $project -c Release --no-build -- $demoData
if ($LASTEXITCODE -ne 0) { throw "Document generation failed." }

Get-ChildItem (Join-Path $demoData "policies") | Select-Object Name, Length | Format-Table -AutoSize
