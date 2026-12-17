#!/bin/bash
set -euo pipefail

cd "$(dirname "$0")/.."
root="$PWD"
cmake_command="${CMAKE:-cmake}"
if ! command -v "$cmake_command" >/dev/null && [[ -x "$root/.build/tools/cmake/data/bin/cmake" ]]; then
    cmake_command="$root/.build/tools/cmake/data/bin/cmake"
fi
if ! command -v "$cmake_command" >/dev/null; then
    echo "CMake is required. Install it with brew install cmake or set CMAKE to its path." >&2
    exit 1
fi

# mediaremote-adapter v0.9.1
adapter_revision=ca788dc4375c50433e64c7891a8002eda2018a3d
adapter_source="$root/.build/vendor/$adapter_revision"
adapter_build="$root/.build/adapter/$adapter_revision"
mkdir -p "$root/.build/vendor" "$root/dist"

staging=$(mktemp -d "$root/.build/bundle.XXXXXX")
trap 'rm -rf "$staging"' EXIT
if [[ ! -f "$adapter_source/CMakeLists.txt" ]]; then
    mkdir "$staging/source"
    curl -fLSs --retry 2 "https://codeload.github.com/ungive/mediaremote-adapter/tar.gz/$adapter_revision" \
        | tar -xz --strip-components=1 -C "$staging/source"
    mv "$staging/source" "$adapter_source"
fi

"$cmake_command" -S "$adapter_source" -B "$adapter_build" \
    -DCMAKE_BUILD_TYPE=Release -DCMAKE_OSX_DEPLOYMENT_TARGET=14.0
"$cmake_command" --build "$adapter_build" --parallel
swift build --configuration release --product CoolSleep
swift_bin=$(swift build --configuration release --show-bin-path)

app="$staging/Cool Sleep.app"
contents="$app/Contents"
mkdir -p "$contents/MacOS" "$contents/Resources" "$contents/Frameworks"
cp App/Info.plist "$contents/Info.plist"
cp "$swift_bin/CoolSleep" "$contents/MacOS/CoolSleep"
ditto Sources/CoolSleep/Resources "$contents/Resources"
cp App/Fonts/Digital-7-Mono.ttf App/Fonts/Digital-7-LICENSE.txt "$contents/Resources/"
cp "$adapter_source/bin/mediaremote-adapter.pl" "$contents/Resources/"
cp "$adapter_source/LICENSE" "$contents/Resources/MediaRemoteAdapter-LICENSE.txt"
ditto "$adapter_build/MediaRemoteAdapter.framework" "$contents/Frameworks/MediaRemoteAdapter.framework"

codesign --force --sign - "$app"
codesign --verify --deep --strict "$app"
destination="$root/dist/Cool Sleep.app"
if [[ -e "$destination" ]]; then
    mv "$destination" "$staging/previous.app"
fi
if ! mv "$app" "$destination"; then
    if [[ -e "$staging/previous.app" ]]; then
        mv "$staging/previous.app" "$destination"
    fi
    exit 1
fi
printf '%s\n' "$destination"
