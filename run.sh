#!/bin/sh
# Startet NeutrinoUI.Desktop (Standardprojekt); weitere Argumente gehen an die App.
exec dotnet run --project "$(dirname "$0")/NeutrinoUI.Desktop" -- "$@"
