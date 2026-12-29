#!/usr/bin/env bash
set -euo pipefail

die() { echo "SlateMD: $*" >&2; exit 1; }

if [[ $# -gt 1 || (${1:-} != --no-build && $# -gt 0) ]]; then
    echo "Usage: bash scripts/install.sh [--no-build]"
    echo "Use --no-build to install an existing publish from artifacts/."
    [[ ${1:-} == --help ]] && exit 0
    exit 2
fi

root=$(cd "$(dirname "${BASH_SOURCE[0]}")/.." && pwd)
case "$(uname -s)" in
    MINGW*|MSYS*)
        command -v create-shortcut >/dev/null || die "Run this script in Git Bash from Git for Windows."
        case "${PROCESSOR_ARCHITEW6432:-${PROCESSOR_ARCHITECTURE:-}}" in
            AMD64) runtime=win-x64 ;;
            ARM64) runtime=win-arm64 ;;
            *) die "Unsupported Windows processor." ;;
        esac
        parent="$(cygpath -u "${LOCALAPPDATA:?}")/Programs"
        menu="$(cygpath -u "${APPDATA:?}")/Microsoft/Windows/Start Menu/Programs"
        shortcut="$menu/SlateMD.lnk"
        destination="$parent/SlateMD"
        executable=SlateMD.exe
        marker=.slatemd-install
        ;;
    Darwin)
        case "$(uname -m)" in
            arm64) runtime=osx-arm64 ;;
            x86_64) runtime=osx-x64 ;;
            *) die "Unsupported Mac processor." ;;
        esac
        parent="${HOME:?}/Applications"
        destination="$parent/SlateMD.app"
        executable=SlateMD
        marker=Contents/Resources/.slatemd-install
        ;;
    *) die "Use Git Bash on Windows or Bash on macOS." ;;
esac

if [[ -L $destination || ( -e $destination && ! -f $destination/$marker ) ]]; then
    die "Another installation already exists at $destination. Move it aside first."
fi
if [[ $runtime == win-* && -e $shortcut && ! -d $destination ]]; then
    die "A shortcut already exists at $shortcut. Move it aside first."
fi

if [[ ${1:-} != --no-build ]]; then
    bash "$root/scripts/publish.sh" "$runtime"
fi
source_dir="$root/artifacts/$runtime"
for file in "$executable" SlateMD.dll SlateMD.runtimeconfig.json Welcome.md; do
    [[ -f $source_dir/$file ]] || die "Missing $file. Run bash scripts/publish.sh $runtime first."
done

# Stage beside the destination so updating never mixes two releases.
mkdir -p "$parent"
stage=$(mktemp -d "$parent/.slatemd.XXXXXXXX")
cleanup() {
    if [[ -d $stage/previous && ! -e $destination ]]; then
        mv "$stage/previous" "$destination" || return
    fi
    rm -rf -- "$stage"
}
trap cleanup EXIT

if [[ $runtime == osx-* ]]; then
    app="$stage/SlateMD.app"
    mkdir -p "$app/Contents/MacOS" "$app/Contents/Resources"
    cp -R "$source_dir/." "$app/Contents/MacOS/"
    cp "$root/src/SlateMD/Assets/Info.plist" "$app/Contents/"
    cp "$root/src/SlateMD/Assets/SlateMD.icns" "$app/Contents/Resources/"
    chmod +x "$app/Contents/MacOS/SlateMD"
    touch "$app/$marker"
    plutil -lint "$app/Contents/Info.plist"
    codesign --force --sign - "$app"
    codesign --verify "$app"
else
    app="$stage/SlateMD"
    mkdir -p "$app" "$menu"
    cp -R "$source_dir/." "$app/"
    touch "$app/$marker"
fi

if [[ -d $destination ]]; then
    mv "$destination" "$stage/previous" || die "Close SlateMD and try again."
fi
mv "$app" "$destination"
if [[ $runtime == win-* ]]; then
    create-shortcut "$(cygpath -aw "$destination/$executable")" "$(cygpath -aw "$shortcut")"
    "$destination/$executable" --register-file-types || die "Could not register SlateMD in Open with."
    echo "Installed in $destination. Open SlateMD from the Start menu."
else
    # Refresh this bundle's document declarations without setting a default handler.
    registrar=/System/Library/Frameworks/CoreServices.framework/Frameworks/LaunchServices.framework/Support/lsregister
    if [[ -x $registrar ]]; then
        "$registrar" -f "$destination" || echo "Open SlateMD once in Finder to refresh Open With." >&2
    fi
    echo "Installed in $destination. Open SlateMD from Finder."
fi
echo "Use Open With to choose SlateMD. Your default apps have not been changed."
