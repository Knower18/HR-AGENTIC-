<#
.SYNOPSIS
    Starts the whole demo stack in three PowerShell windows: Qdrant, the API and the Angular client.
    Anything that is already listening on its port is left alone.

    Qdrant  -> http://localhost:6333 (HTTP) / 6334 (gRPC)   run-qdrant.ps1
    API     -> http://localhost:5100  (Scalar docs at /scalar/v1)   run-api.ps1
    Client  -> http://localhost:4300                         run-client.ps1
#>
[CmdletBinding()]
param(
    [switch]$NoClient,     # start only Qdrant + API
    [int]$ApiTimeoutSec = 180
)

$ErrorActionPreference = "Stop"
$root = Split-Path -Parent $MyInvocation.MyCommand.Path

function Test-Port {
    param([int]$Port)
    $listening = Get-NetTCPConnection -State Listen -ErrorAction SilentlyContinue | Where-Object { $_.LocalPort -eq $Port }
    return @($listening).Count -gt 0
}

function Start-Window {
    param([string]$Title, [string]$Script)
    $command = "`$Host.UI.RawUI.WindowTitle = '$Title'; & '$Script'"
    Start-Process -FilePath "powershell.exe" -ArgumentList "-NoExit", "-ExecutionPolicy", "Bypass", "-Command", $command | Out-Null
}

function Wait-Http {
    param([string]$Url, [int]$TimeoutSec, [string]$What)
    $deadline = (Get-Date).AddSeconds($TimeoutSec)
    while ((Get-Date) -lt $deadline) {
        try {
            $r = Invoke-WebRequest -Uri $Url -UseBasicParsing -TimeoutSec 3
            if ($r.StatusCode -eq 200) { return $true }
        } catch { }
        Start-Sleep -Seconds 1
    }
    Write-Host "WARNING: $What did not answer at $Url within $TimeoutSec s (check its window)." -ForegroundColor Yellow
    return $false
}

Write-Host "HR Assistant - starting the demo stack from $root" -ForegroundColor White

if (-not (Test-Path (Join-Path $root "src\HrAssistant.Api\.env"))) {
    Write-Host "WARNING: src\HrAssistant.Api\.env is missing. Copy .env.example to .env and set OPENAI_API_KEY first." -ForegroundColor Yellow
}

# ---- 1. Qdrant --------------------------------------------------------------------------------------------------
if (Test-Port 6333) {
    Write-Host "[skip] Qdrant already listening on :6333"
} else {
    Write-Host "[start] Qdrant (tools\qdrant\qdrant.exe)"
    Start-Window -Title "HrAssistant - Qdrant" -Script (Join-Path $root "run-qdrant.ps1")
    [void](Wait-Http -Url "http://localhost:6333/readyz" -TimeoutSec 30 -What "Qdrant")
}

# ---- 2. API -----------------------------------------------------------------------------------------------------
if (Test-Port 5100) {
    Write-Host "[skip] API already listening on :5100"
} else {
    Write-Host "[start] API (dotnet run, applies migrations + seeds demo data on first start)"
    Start-Window -Title "HrAssistant - API" -Script (Join-Path $root "run-api.ps1")
    if (Wait-Http -Url "http://localhost:5100/api/health" -TimeoutSec $ApiTimeoutSec -What "the API") {
        try {
            $health = Invoke-RestMethod -Uri "http://localhost:5100/api/health" -TimeoutSec 10
            Write-Host ("        health: {0} (database={1}, qdrant={2}, openai={3})" -f $health.status, $health.checks.database.status, $health.checks.qdrant.status, $health.checks.openai.status)
        } catch { }
    }
}

# ---- 3. Angular client ------------------------------------------------------------------------------------------
if ($NoClient) {
    Write-Host "[skip] client (-NoClient)"
} elseif (Test-Port 4300) {
    Write-Host "[skip] Angular dev server already listening on :4300"
} else {
    Write-Host "[start] Angular dev server (npm start, proxies /api to :5100)"
    Start-Window -Title "HrAssistant - Client" -Script (Join-Path $root "run-client.ps1")
}

Write-Host ""
Write-Host "URLs" -ForegroundColor White
Write-Host "  UI          http://localhost:4300"
Write-Host "  API         http://localhost:5100"
Write-Host "  API docs    http://localhost:5100/scalar/v1"
Write-Host "  Health      http://localhost:5100/api/health"
Write-Host "  Qdrant      http://localhost:6333/dashboard"
Write-Host ""
Write-Host "Demo accounts: admin@demo-hr.local / Admin123!  |  hr.manager@demo-hr.local / Manager123!  |  sara.ahmed@demo-hr.local / Employee123!"
Write-Host "First start ingests the 9 demo documents in the background (about a minute with OpenAI); watch the Documents page until all are Ready."
