#!/usr/bin/env bash
# 產出 Windows 與 Linux 的 x64 單一執行檔（內含 .NET runtime，不需另外安裝）。
# 用法：./build.sh [windows|linux|all]   需要 .NET 10 SDK。
set -euo pipefail
cd "$(dirname "$0")"

DOTNET="${DOTNET:-dotnet}"
TARGET="${1:-all}"
COMMON=(-c Release --self-contained true -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true
        -p:EnableCompressionInSingleFile=true -p:DebugType=none)

"$DOTNET" test Tests/CoolSleep.Shared.Tests --nologo -v quiet

if [[ "$TARGET" == all || "$TARGET" == windows ]]; then
  rm -rf dist/windows-x64
  "$DOTNET" publish Windows/CoolSleep.Windows.csproj -r win-x64 "${COMMON[@]}" -o dist/windows-x64
fi

if [[ "$TARGET" == all || "$TARGET" == linux ]]; then
  rm -rf dist/linux-x64
  "$DOTNET" publish Linux/CoolSleep.Linux.csproj -r linux-x64 "${COMMON[@]}" -o dist/linux-x64
  chmod +x dist/linux-x64/CoolSleep
fi

ls -lh dist/*/
