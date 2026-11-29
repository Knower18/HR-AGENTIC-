# Runs all tests (integration tests use LocalDB database HrAssistantTests under D:\HrAssistant\data)
$root = Split-Path -Parent $MyInvocation.MyCommand.Path
. "$root\env.ps1"
dotnet test "$root\HrAssistant.sln" --nologo
exit $LASTEXITCODE
