#!/usr/bin/env bash
# Builds bgfx's shader compiler (shaderc) from the commits pinned in ThirdParty/bgfx/VERSION.txt, outside the
# repository. Needs git, make and the Xcode Command Line Tools (clang); full Xcode is not needed. macOS arm64 only.
#
#   tools/shaders/build-shaderc.sh [cache folder]     default: ~/Library/Caches/Wisko/shaderc
#
# Prints the path of the shaderc binary on the last line. Nothing in the repository is changed.
set -euo pipefail

BGFX_COMMIT=abf165d8a78f962ad05da05f10adf0380bce286d
BX_COMMIT=74adb68722ba342ac557523aad68a4e1a1037b66
BIMG_COMMIT=8fc52fdd4be9099821ee7953c988e96adf52cd1d
EXPECTED_VERSION="1.19.163"

repo="$(cd "$(dirname "$0")/../.." && pwd)"
cache="${1:-$HOME/Library/Caches/Wisko/shaderc}"

# The pins must match the vendored runtime's record, so shaderc and libbgfx.dylib come from the same sources.
for pin in "$BGFX_COMMIT" "$BX_COMMIT" "$BIMG_COMMIT"; do
  grep -q "$pin" "$repo/ThirdParty/bgfx/VERSION.txt" || { echo "error: $pin is not in ThirdParty/bgfx/VERSION.txt" >&2; exit 1; }
done

if [[ "$(uname -s)/$(uname -m)" != "Darwin/arm64" ]]; then
  echo "error: this script builds the macOS arm64 shaderc (this is $(uname -s)/$(uname -m))" >&2
  exit 1
fi

fetch() { # name commit: a shallow, read-only checkout of exactly that commit
  local dir="$cache/$1"
  if [[ -d "$dir/.git" ]] && [[ "$(git -C "$dir" rev-parse HEAD)" == "$2" ]] && [[ -z "$(git -C "$dir" status --porcelain --untracked-files=no)" ]]; then
    return
  fi
  rm -rf "$dir"
  mkdir -p "$dir"
  git -C "$dir" init -q
  git -C "$dir" remote add origin "https://github.com/bkaradzic/$1.git"
  git -C "$dir" remote set-url --push origin DISABLED-no-push
  git -C "$dir" fetch -q --depth 1 origin "$2"
  git -C "$dir" checkout -q FETCH_HEAD
}

mkdir -p "$cache"
fetch bgfx "$BGFX_COMMIT"
fetch bx "$BX_COMMIT"
fetch bimg "$BIMG_COMMIT"

cd "$cache/bgfx"
export MACOSX_DEPLOYMENT_TARGET=14.0   # as for libbgfx.dylib (VERSION.txt)
../bx/tools/bin/darwin/genie --with-tools --gcc=osx-arm64 gmake >/dev/null
make -C .build/projects/gmake-osx-arm64 config=release -j"$(sysctl -n hw.ncpu)" shaderc >"$cache/shaderc-build.log" 2>&1 \
  || { echo "error: the shaderc build failed; see $cache/shaderc-build.log" >&2; exit 1; }

shaderc="$cache/bgfx/.build/osx-arm64/bin/shadercRelease"
version="$("$shaderc" --version | sed -n 's/.*version \([0-9][0-9.]*[0-9]\).*/\1/p')"
if [[ "$version" != "$EXPECTED_VERSION" ]]; then
  echo "error: shaderc reports version '$version', expected $EXPECTED_VERSION" >&2
  exit 1
fi

echo "shaderc $version  sha256 $(shasum -a 256 "$shaderc" | cut -d' ' -f1)"
echo "clang: $(clang --version | head -1)"
echo "$shaderc"
