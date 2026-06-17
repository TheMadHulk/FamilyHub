@echo off
set "ROOT=%~dp0.."
cd /d "%ROOT%"
dotnet run --project "%ROOT%\src\FamilyHub.Web" %*
