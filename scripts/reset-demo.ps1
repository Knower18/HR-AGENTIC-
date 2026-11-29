<#
.SYNOPSIS
    Resets the DEV demo environment so the next run-api.ps1 starts from a clean, freshly seeded state
    (Sara back to 21 days, no leave requests, no chats, the 9 policy documents re-ingested).

.DESCRIPTION
    1. Stops the API if something is listening on port 5100 (the process owning the port).
    2. Drops the LocalDB database "HrAssistant" (SINGLE_USER WITH ROLLBACK IMMEDIATE, then DROP DATABASE) and
       removes leftover D:\HrAssistant\data\HrAssistant.mdf / HrAssistant_log.ldf. The test databases
       (HrAssistantTests*) are NOT touched.
    3. Deletes the Qdrant collection "hr_documents" (REST DELETE; falls back to removing the collection folder
       when Qdrant is not running).
    4. Empties D:\HrAssistant\storage\documents (uploaded/seeded files). DataProtection keys are kept.

    The script never starts anything: run run-api.ps1 (or run-all.ps1) afterwards. Startup applies the EF Core
    migration, DbSeeder recreates the accounts and DemoDocumentSeeder re-queues the 9 documents for ingestion.

.EXAMPLE
    powershell -ExecutionPolicy Bypass -File D:\HrAssistant\scripts\reset-demo.ps1
    powershell -ExecutionPolicy Bypass -File D:\HrAssistant\scripts\reset-demo.ps1 -Force   # no confirmation prompt
#>
[CmdletBinding()]
param(
    [string]$Root = "",
    [string]$DatabaseName = "HrAssistant",
    [string]$LocalDbInstance = "MSSQLLocalDB",
    [string]$QdrantHttpUrl = "http://localhost:6333",
    [string]$QdrantCollection = "hr_documents",
    [int]$ApiPort = 5100,
    [switch]$Force
)

$ErrorActionPreference = "Stop"
if (-not $Root) { $Root = Split-Path -Parent (Split-Path -Parent $MyInvocation.MyCommand.Path) }
$dataDir = Join-Path $Root "data"
$storageDocs = Join-Path $Root "storage\documents"
$qdrantCollectionDir = Join-Path $Root "tools\qdrant\storage\collections\$QdrantCollection"

Write-Host "HR Assistant - reset demo environment ($Root)" -ForegroundColor White
Write-Host "  database   : (localdb)\$LocalDbInstance / $DatabaseName  (+ $dataDir\$DatabaseName.mdf, ${DatabaseName}_log.ldf)"
Write-Host "  qdrant     : $QdrantHttpUrl/collections/$QdrantCollection"
Write-Host "  storage    : $storageDocs"
if (-not $Force) {
    $answer = Read-Host "This deletes all demo data (leave requests, chats, documents). Type RESET to continue"
    if ($answer -ne "RESET") { Write-Host "Aborted."; exit 2 }
}

# ---- 1. Stop the API --------------------------------------------------------------------------------------------
$owner = Get-NetTCPConnection -State Listen -ErrorAction SilentlyContinue | Where-Object { $_.LocalPort -eq $ApiPort } | Select-Object -First 1
if ($null -ne $owner) {
    $proc = Get-Process -Id $owner.OwningProcess -ErrorAction SilentlyContinue
    if ($null -ne $proc) {
        Write-Host ("[api] stopping {0} (pid {1}) listening on :{2}" -f $proc.ProcessName, $proc.Id, $ApiPort)
        Stop-Process -Id $proc.Id -Force
        for ($i = 0; $i -lt 20; $i++) {
            Start-Sleep -Milliseconds 500
            $still = Get-NetTCPConnection -State Listen -ErrorAction SilentlyContinue | Where-Object { $_.LocalPort -eq $ApiPort }
            if (-not $still) { break }
        }
    }
} else {
    Write-Host "[api] nothing listening on :$ApiPort"
}

# ---- 2. Drop the dev database -----------------------------------------------------------------------------------
Write-Host "[db] ensuring LocalDB instance '$LocalDbInstance' is running"
& sqllocaldb start $LocalDbInstance | Out-Null

Add-Type -AssemblyName System.Data
$masterCs = "Server=(localdb)\$LocalDbInstance;Database=master;Trusted_Connection=True;Connect Timeout=30"
$dropSql = @"
IF DB_ID('$DatabaseName') IS NOT NULL
BEGIN
    ALTER DATABASE [$DatabaseName] SET SINGLE_USER WITH ROLLBACK IMMEDIATE;
    DROP DATABASE [$DatabaseName];
END
"@
$connection = New-Object System.Data.SqlClient.SqlConnection($masterCs)
try {
    $connection.Open()
    $command = $connection.CreateCommand()
    $command.CommandText = "SELECT CASE WHEN DB_ID('$DatabaseName') IS NULL THEN 0 ELSE 1 END"
    $exists = [int]$command.ExecuteScalar()
    if ($exists -eq 1) {
        Write-Host "[db] dropping database $DatabaseName"
        $command.CommandText = $dropSql
        $command.CommandTimeout = 120
        [void]$command.ExecuteNonQuery()
    } else {
        Write-Host "[db] database $DatabaseName is not attached (nothing to drop)"
    }
}
finally {
    $connection.Dispose()
}

# DROP DATABASE removes the files of an attached database; clean up anything left behind (dev DB only).
foreach ($file in @("$DatabaseName.mdf", "${DatabaseName}_log.ldf")) {
    $path = Join-Path $dataDir $file
    if (Test-Path $path) {
        Write-Host "[db] deleting leftover $path"
        Remove-Item -Path $path -Force
    }
}

# ---- 3. Delete the Qdrant collection ----------------------------------------------------------------------------
$qdrantUp = $false
try {
    $null = Invoke-RestMethod -Uri "$QdrantHttpUrl/readyz" -TimeoutSec 3
    $qdrantUp = $true
} catch { $qdrantUp = $false }

if ($qdrantUp) {
    try {
        $result = Invoke-RestMethod -Method Delete -Uri "$QdrantHttpUrl/collections/$QdrantCollection" -TimeoutSec 30
        Write-Host ("[qdrant] collection '{0}' deleted (result={1})" -f $QdrantCollection, $result.result)
    }
    catch [System.Net.WebException] {
        $resp = $_.Exception.Response
        if ($null -ne $resp -and [int]$resp.StatusCode -eq 404) {
            Write-Host "[qdrant] collection '$QdrantCollection' did not exist"
        } else {
            throw
        }
    }
} elseif (Test-Path $qdrantCollectionDir) {
    Write-Host "[qdrant] not running; removing collection folder $qdrantCollectionDir"
    Remove-Item -Path $qdrantCollectionDir -Recurse -Force
} else {
    Write-Host "[qdrant] not running and no collection folder found; nothing to do"
}

# ---- 4. Empty the document storage ------------------------------------------------------------------------------
if (Test-Path $storageDocs) {
    $files = @(Get-ChildItem -Path $storageDocs -File -Force)
    Write-Host ("[storage] deleting {0} file(s) in {1}" -f $files.Count, $storageDocs)
    foreach ($f in $files) { Remove-Item -Path $f.FullName -Force }
} else {
    Write-Host "[storage] $storageDocs does not exist; nothing to do"
}

Write-Host ""
Write-Host "Reset complete. Next: run-api.ps1 (or run-all.ps1) - it recreates the schema, seeds the demo accounts" -ForegroundColor Green
Write-Host "and re-ingests the 9 policy documents (needs Qdrant + a valid OPENAI_API_KEY; about a minute)." -ForegroundColor Green
exit 0
