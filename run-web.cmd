@echo off
rem Builds and runs KarshCMS on the web, and builds again after every change to the source.
rem Stop debugging in Visual Studio first: only one copy can use the address.
cd /d "%~dp0"
title KarshCMS web - leave this window open
set DOTNET_WATCH_RESTART_ON_RUDE_EDIT=1
:again
echo Building and starting KarshCMS. Open https://localhost:7050 in a minute. Messages are written to run-web.log.
dotnet --version > run-web.log 2>&1
dotnet watch --non-interactive --no-hot-reload --project KarshCMS.Web run --launch-profile https >> run-web.log 2>&1
echo It stopped. The reason is at the end of run-web.log. Starting again in 10 seconds.
timeout /t 10
goto again
