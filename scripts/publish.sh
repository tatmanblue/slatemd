#!/usr/bin/env bash
set -euo pipefail

root=$(cd "$(dirname "${BASH_SOURCE[0]}")/.." && pwd)

if [[ $# -eq 0 || $1 == --help ]]; then
    echo "Usage: bash scripts/publish.sh win-x64 [osx-arm64 osx-x64 linux-x64 ...]"
    [[ $# -gt 0 ]] && exit 0
    exit 2
fi

command -v dotnet >/dev/null || { echo "Install the .NET 11 SDK to publish SlateMD." >&2; exit 1; }

for runtime in "$@"; do
    if [[ ! $runtime =~ ^[a-z0-9]+(-[a-z0-9]+)+$ ]]; then
        echo "Invalid .NET runtime identifier: $runtime" >&2
        exit 2
    fi
    dotnet publish "$root/src/SlateMD/SlateMD.csproj" \
        --configuration Release --runtime "$runtime" --self-contained true \
        --output "$root/artifacts/$runtime"
done
