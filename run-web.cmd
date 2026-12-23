@echo off
rem Builds and runs KarshCMS on the web, and builds again after every change to the source.
rem Stop debugging in Visual Studio first: only one copy can use the address.
cd /d "%~dp0"
title KarshCMS - leave this window open
set DOTNET_WATCH_RESTART_ON_RUDE_EDIT=1
dotnet restore KarshCMS.Web
dotnet watch --non-interactive --no-hot-reload --project KarshCMS.Web run --launch-profile https
pause
