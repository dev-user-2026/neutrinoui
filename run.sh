#!/usr/bin/env sh
set -e
DIR="$(cd "$(dirname "$0")" && pwd)"
exec dotnet run --project "$DIR/NeutrinoUI.Desktop" -- "$@"
