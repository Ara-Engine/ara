# Builds and starts the command line in a copy of the repository on Windows. A downloaded engine has ara.exe instead.
$root = (Resolve-Path "$PSScriptRoot\..\..").Path
$own = if ($env:ARA_HOME) { $env:ARA_HOME } else { "$env:LOCALAPPDATA\Ara Engine" }
$dotnet = "$own\dotnet", "$root\.tools\dotnet", "$env:USERPROFILE\.dotnet", "$env:ProgramFiles\dotnet" | Where-Object { Test-Path "$_\sdk\10.*" } | Select-Object -First 1
if (-not $dotnet) {
    Write-Host "Getting the .NET 10 SDK from Microsoft"
    Invoke-WebRequest -UseBasicParsing https://dot.net/v1/dotnet-install.ps1 -OutFile "$env:TEMP\ara-dotnet-install.ps1"
    & "$env:TEMP\ara-dotnet-install.ps1" -Channel 10.0 -InstallDir "$root\.tools\dotnet"
    Remove-Item "$env:TEMP\ara-dotnet-install.ps1"
    $dotnet = "$root\.tools\dotnet"
}
$env:DOTNET_ROOT = $dotnet; $env:DOTNET_CLI_TELEMETRY_OPTOUT = $env:DOTNET_NOLOGO = "1"
$tool = "$root\out\core\cli\ara.exe"
$newest = (Get-ChildItem "$root\core\cli\*.cs*" | Sort-Object LastWriteTime | Select-Object -Last 1).LastWriteTime
if (-not (Test-Path $tool) -or (Get-Item $tool).LastWriteTime -lt $newest) {
    & "$dotnet\dotnet.exe" build "$root\core\cli" -v q -nologo
    if ($LASTEXITCODE) { exit $LASTEXITCODE }
}
& $tool @args
exit $LASTEXITCODE
