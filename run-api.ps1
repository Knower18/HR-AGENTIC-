# Runs the HR Assistant API on http://localhost:5100 (Development: migrations + demo seeding on startup)
$root = Split-Path -Parent $MyInvocation.MyCommand.Path
. "$root\env.ps1"
$env:ASPNETCORE_ENVIRONMENT = "Development"
dotnet run --project "$root\src\HrAssistant.Api\HrAssistant.Api.csproj" --launch-profile http
