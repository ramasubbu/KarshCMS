# Builds the app of one site, or opens it to try it out.
#   build-app site1 run             opens it on this computer (the web site must be running)
#   build-app site1 run-android     opens it on the connected phone or running emulator
#   build-app site1 windows         makes the Windows app in dist\site1\windows
#   build-app site1 android         makes the Android app (.apk and .aab) in dist\site1\android
#   build-app site1 ios | mac       makes the Apple apps; run this on a Mac with: pwsh build-app.ps1 site1 ios
# Add -Test to build an app that opens the "server" address although "live" is still empty.
param([Parameter(Mandatory)][string]$Site, [ValidateSet('run','run-android','windows','android','ios','mac')][string]$For = 'run', [switch]$Test)
$ErrorActionPreference = 'Stop'
$root = $PSScriptRoot
$app = Join-Path $root 'KarshCMS'
$folder = Join-Path (Join-Path (Join-Path $root 'KarshCMS.Shared') 'sites') $Site
if ($Site -eq 'default' -or $Site -notmatch '^[a-z][a-z0-9]*$' -or -not (Test-Path (Join-Path $folder 'site.json'))) {
    $names = (Get-ChildItem (Split-Path $folder) -Directory | Where-Object Name -ne 'default' | ForEach-Object Name) -join ', '
    Write-Host "There is no site named $Site. Sites: $names. Use add-site to make one." -ForegroundColor Red; exit 1
}
$set = Get-Content (Join-Path $folder 'site.json') -Raw | ConvertFrom-Json
if ($For -notlike 'run*' -and -not $Test -and $set.live -notlike 'https://*') {
    Write-Host "Put the site's real address, such as https://$Site.example.com, in ""live"" in KarshCMS.Shared\sites\$Site\site.json first. An app for other people can't open $($set.server)." -ForegroundColor Red
    Write-Host "To build it for a trial on this computer anyway, add -Test."; exit 1
}
$proj = Join-Path $app 'KarshCMS.csproj'
$out = Join-Path (Join-Path (Join-Path $root 'dist') $Site) $For
$one = "-p:KarshSite=$Site"
switch ($For) {
    'run' { dotnet build $proj -t:Run -f net10.0-windows10.0.19041.0 -c Debug $one }
    'run-android' {
        # The phone reaches this computer's test server through the cable or the emulator.
        $adb = @("${env:ProgramFiles(x86)}\Android\android-sdk", "$env:LOCALAPPDATA\Android\Sdk", "$env:ANDROID_HOME") | ForEach-Object { "$_\platform-tools\adb.exe" } | Where-Object { Test-Path $_ } | Select-Object -First 1
        $port = ([uri]$set.server).Port
        if ($adb) { & $adb reverse "tcp:$port" "tcp:$port" } else { Write-Host 'adb was not found, so the app may not reach the test server on this computer.' -ForegroundColor Yellow }
        dotnet build $proj -t:Run -f net10.0-android -c Debug $one
    }
    'windows' { dotnet publish $proj -f net10.0-windows10.0.19041.0 -c Release $one -p:RuntimeIdentifierOverride=win-x64 -o $out }
    'android' { dotnet publish $proj -f net10.0-android -c Release $one '-p:AndroidPackageFormats=aab%3Bapk' -o $out }
    'ios' { dotnet publish $proj -f net10.0-ios -c Release $one -p:ArchiveOnBuild=true -o $out }
    'mac' { dotnet publish $proj -f net10.0-maccatalyst -c Release $one -p:CreatePackage=true -o $out }
}
if ($LASTEXITCODE -ne 0) { Write-Host 'The build stopped. The reason is above.' -ForegroundColor Red; exit $LASTEXITCODE }
if ($For -notlike 'run*') { Write-Host "Ready: $out" -ForegroundColor Green }
