# Dev environment for HrAssistant (C: is full -> everything lives on D:)
$env:DOTNET_ROOT = "D:\dotnet"
$env:PATH = "D:\dotnet;" + $env:PATH
$env:NUGET_PACKAGES = "D:\nuget-packages"
$env:NUGET_HTTP_CACHE_PATH = "D:\nuget-http-cache"
$env:NUGET_PLUGINS_CACHE_PATH = "D:\nuget-plugins-cache"
$env:MSBUILDTERMINALLOGGER = "off"
$env:DOTNET_CLI_HOME = "D:\dotnet-home"
$env:DOTNET_CLI_TELEMETRY_OPTOUT = "1"
$env:DOTNET_SKIP_FIRST_TIME_EXPERIENCE = "1"
$env:npm_config_cache = "D:\npm-cache"
$env:TEMP = "D:\tmp"
$env:TMP = "D:\tmp"
