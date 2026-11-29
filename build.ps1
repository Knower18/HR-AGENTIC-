# Builds the whole solution
$root = Split-Path -Parent $MyInvocation.MyCommand.Path
. "$root\env.ps1"
dotnet build "$root\HrAssistant.sln" -c Debug
exit $LASTEXITCODE
