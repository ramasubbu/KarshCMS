# Runs KarshCMS on this computer, or publishes it for a server.
#   .\install.ps1                 build, start and open the web installer
#   .\install.ps1 -Publish C:\www\karsh
param([string]$Publish = "", [int]$Port = 5263)
$ErrorActionPreference = "Stop"
$web = Join-Path $PSScriptRoot "KarshCMS.Web"
if (-not (Get-Command dotnet -ErrorAction SilentlyContinue)) { throw "Install the .NET 10 SDK first: https://dotnet.microsoft.com/download" }
if ($Publish) {
  dotnet publish $web -c Release -o $Publish
  if ($LASTEXITCODE) { throw "Publishing failed." }
  New-Item -ItemType Directory -Force (Join-Path $Publish "sites") | Out-Null
  Write-Host "Published to $Publish. Give the web server account permission to change the 'sites' folder, start the site, then open /install."
  return
}
dotnet build $web -v minimal
if ($LASTEXITCODE) { throw "The build failed." }
Start-Job { Start-Sleep 5; Start-Process "http://localhost:$using:Port/install" } | Out-Null
Push-Location $web
try { $env:ASPNETCORE_ENVIRONMENT = "Development"; dotnet run --no-build --no-launch-profile --urls "http://localhost:$Port" } finally { Pop-Location }
