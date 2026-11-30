@echo off
rem Startet NeutrinoUI.Desktop (Standardprojekt); weitere Argumente werden an die App weitergegeben.
dotnet run --project "%~dp0NeutrinoUI.Desktop" -- %*
