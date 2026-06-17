@echo off
taskkill /F /IM FamilyHub.Web.exe >nul 2>&1
taskkill /F /IM FamilyHub.Web >nul 2>&1
echo Done. Stopped all Family Hub processes.
