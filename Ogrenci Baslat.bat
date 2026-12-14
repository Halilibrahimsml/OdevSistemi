@echo off
cd /d "%~dp0"
echo Ogrenci ekrani aciliyor...
start "OdevSistemi Ogrenci" cmd /c dotnet run --project src\OdevSistemi.StudentUI
