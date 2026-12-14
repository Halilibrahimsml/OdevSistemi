@echo off
cd /d "%~dp0"
echo Sunucu kapatiliyor...
taskkill /f /im OdevSistemi.Server.exe >nul 2>&1
timeout /t 2 >nul
del /q src\OdevSistemi.Server\odevsistemi.db* 2>nul
echo Veritabani silindi. Sunucu bir sonraki acilista sifirdan olusturacak.
pause
