@echo off
cd /d "%~dp0"

echo Eski acik kalan sunucu/egitmen pencereleri kapatiliyor...
taskkill /f /im OdevSistemi.Server.exe >nul 2>&1
taskkill /f /im OdevSistemi.InstructorUI.exe >nul 2>&1
timeout /t 2 >nul

echo Sunucu baslatiliyor...
start "OdevSistemi SUNUCU - kapatmayin" cmd /k dotnet run --project src\OdevSistemi.Server

echo Sunucunun acilmasi bekleniyor...
:bekle
timeout /t 2 >nul
curl -s http://localhost:5000/api/health >nul 2>&1 || goto bekle

echo Sunucu hazir, egitmen ekrani aciliyor...
start "OdevSistemi Egitmen" cmd /c dotnet run --project src\OdevSistemi.InstructorUI
