# Adds a site and its app.
#   add-site site3 "My third site"
#   add-site shop "My Shop" -Domains shop.example.com,www.shop.example.com -Color "#7c3aed" -Modules ecommerce
# The running web server creates the site within a minute, in the main site's database with the table prefix shop_.
# The login is the main site's administrator.
param([Parameter(Mandatory)][string]$Site, [string]$Name = $Site, [string[]]$Domains = @(), [string]$Color = '#0b6e4f', [string[]]$Modules = @(), [ValidateSet('main','sqlite')][string]$Database = 'main', [string]$Company = 'com.karshtech')
$ErrorActionPreference = 'Stop'
$root = $PSScriptRoot
$Domains = @($Domains | ForEach-Object { $_ -split ',' } | ForEach-Object { $_.Trim() } | Where-Object { $_ })
$Modules = @($Modules | ForEach-Object { $_ -split ',' } | ForEach-Object { $_.Trim() } | Where-Object { $_ })
if ($Site -cnotmatch '^[a-z][a-z0-9]{1,14}$') { Write-Host 'Use 2 to 15 small letters and numbers for the site, starting with a letter.' -ForegroundColor Red; exit 1 }
if ($Color -notmatch '^#[0-9a-fA-F]{6}$') { Write-Host 'Write the colour like #0b6e4f.' -ForegroundColor Red; exit 1 }
$app = Join-Path $root "KarshCMS.Shared\sites\$Site"
if ($Site -eq 'default' -or (Test-Path $app)) { Write-Host "The site $Site exists already." -ForegroundColor Red; exit 1 }
$live = ''
if ($Domains.Count -gt 0) { $live = 'https://' + $Domains[0] }
$xml = [System.Security.SecurityElement]::Escape($Name)
$plain = New-Object System.Text.UTF8Encoding($false)
New-Item -ItemType Directory -Force $app | Out-Null
[IO.File]::WriteAllText("$app\app.props", "<Project>`r`n  <!-- What the stores and the device know this app by. Never change ApplicationId once the app is in a store. Raise ApplicationVersion for every release. -->`r`n  <PropertyGroup>`r`n    <ApplicationTitle>$xml</ApplicationTitle>`r`n    <ApplicationId>$Company.$Site</ApplicationId>`r`n    <ApplicationDisplayVersion>1.0</ApplicationDisplayVersion>`r`n    <ApplicationVersion>1</ApplicationVersion>`r`n    <KarshColor>$Color</KarshColor>`r`n  </PropertyGroup>`r`n</Project>`r`n", $plain)
[IO.File]::WriteAllText("$app\site.json", (ConvertTo-Json ([ordered]@{ site = $Site; name = $Name; domains = $Domains; prefix = $Site + '_'; database = $Database; theme = 'meridian'; profile = 'standard'; language = 'en'; currency = 'INR'; modules = $Modules; color = $Color; start = '/'; server = "http://$Site.localhost:5263"; live = $live })), $plain)
foreach ($part in 'modules', 'themes') { New-Item -ItemType Directory -Force "$app\$part" | Out-Null; [IO.File]::WriteAllText("$app\$part\README.txt", "Put $part for $Site here. No other site sees them.`r`n", $plain) }
Write-Host "Added. The web server makes the site within a minute: http://$Site.localhost:5263" -ForegroundColor Green
Write-Host "If it doesn't open, read KarshCMS.Web\sites\$Site.localhost\setup.log"
Write-Host "Try its app with: build-app $Site run"
