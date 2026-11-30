#!/usr/bin/env sh
set -e
DIR="$(cd "$(dirname "$0")" && pwd)"
CONFIG="Debug"
NORUN=0
for arg in "$@"; do
    case "$arg" in
        --no-run) NORUN=1 ;;
        --release) CONFIG="Release" ;;
    esac
done
dotnet build "$DIR/NeutrinoUI.Desktop/NeutrinoUI.Desktop.csproj" -c "$CONFIG"
if [ "$NORUN" -eq 0 ]; then
    exec "$DIR/NeutrinoUI.Desktop/bin/$CONFIG/net10.0/NeutrinoUI"
fi