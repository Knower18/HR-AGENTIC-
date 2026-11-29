# Starts Qdrant (local Windows binary) with storage under tools/qdrant/storage.
# Downloads the binary on first run (it is not committed to git).
$root = Split-Path -Parent $MyInvocation.MyCommand.Path
$exe = "$root\tools\qdrant\qdrant.exe"
if (-not (Test-Path $exe)) { & "$root\tools\qdrant\get-qdrant.ps1" }
Set-Location "$root\tools\qdrant"
& $exe
