# Downloads the Qdrant Windows binary (not committed to git) next to this script.
# Usage: .\tools\qdrant\get-qdrant.ps1   (run-qdrant.ps1 calls it automatically when qdrant.exe is missing)
param([string]$Version = "v1.20.0")

$here = Split-Path -Parent $MyInvocation.MyCommand.Path
$exe = Join-Path $here "qdrant.exe"
if (Test-Path $exe) { Write-Host "qdrant.exe already present at $exe"; return }

$url = "https://github.com/qdrant/qdrant/releases/download/$Version/qdrant-x86_64-pc-windows-msvc.zip"
$zip = Join-Path $here "qdrant.zip"
Write-Host "Downloading Qdrant $Version ..."
Invoke-WebRequest -Uri $url -OutFile $zip
Expand-Archive -Path $zip -DestinationPath $here -Force
Remove-Item $zip
Write-Host "Qdrant ready: $exe"
