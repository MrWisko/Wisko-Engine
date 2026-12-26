#!/usr/bin/env bash
# Compiles and checks Wisko's bgfx shaders for Metal from the one list in tools/shaders/metal-shaders.txt.
#
#   tools/shaders/metal-shaders.sh compile   compile every listed shader into Engine/.../Shaders/compiled/metal,
#                                            then rewrite tools/shaders/metal-shaders.lock
#   tools/shaders/metal-shaders.sh check     compile into a temporary folder and compare byte for byte with the
#                                            committed binaries (changes nothing); exit 1 on any difference
#   tools/shaders/metal-shaders.sh lock      verify tools/shaders/metal-shaders.lock (no shaderc needed)
#
# compile and check need SHADERC (the binary from build-shaderc.sh) and BGFX_SRC (that checkout's bgfx/src), or the
# default cache of build-shaderc.sh. The lock lists the SHA-256 of every source, include, varying definition and binary,
# so an edited shader that was not recompiled fails "lock" and the headless "Shader toolchain" checks.
set -euo pipefail

repo="$(cd "$(dirname "$0")/../.." && pwd)"
shaders="$repo/Engine/Rendering/Backend/Bgfx/Shaders"
shared="$repo/Engine/Rendering/Universal/Shaders"   # the shading library both backends include (shared/*.glsl)
rel_shaders="Engine/Rendering/Backend/Bgfx/Shaders"
list="$repo/tools/shaders/metal-shaders.txt"
lockfile="$repo/tools/shaders/metal-shaders.lock"
cache="$HOME/Library/Caches/Wisko/shaderc"
SHADERC="${SHADERC:-$cache/bgfx/.build/osx-arm64/bin/shadercRelease}"
BGFX_SRC="${BGFX_SRC:-$cache/bgfx/src}"

entries() { grep -v '^[[:space:]]*#' "$list" | awk 'NF >= 5 { print $1, $2, $3, $4, $5 }'; }

need_shaderc() {
  [[ -x "$SHADERC" && -f "$BGFX_SRC/bgfx_shader.sh" ]] || {
    echo "error: shaderc not found (SHADERC=$SHADERC, BGFX_SRC=$BGFX_SRC); run tools/shaders/build-shaderc.sh" >&2
    exit 1
  }
}

compile_into() { # target folder, log folder: every listed shader, compiled in the shaders folder (relative includes)
  local target="$1" logs="$2" out src stage vdef defs failed=0
  while read -r out src stage vdef defs; do
    mkdir -p "$target/$(dirname "$out")"
    local args=(-f "$src" -o "$target/$out" --type "$stage" --platform osx -p metal --varyingdef "$vdef" -i "$BGFX_SRC"
      -i "$shared" -i "$shaders/universal")
    [[ "$defs" != "-" ]] && args+=(--define "$defs")
    if ! (cd "$shaders" && "$SHADERC" "${args[@]}") >"$logs/$(basename "$out").log" 2>&1; then
      echo "FAILED  $src -> $out:" >&2
      sed 's/^/    /' "$logs/$(basename "$out").log" >&2
      failed=1
    fi
  done < <(entries)
  return $failed
}

resolve() { # including file (repo-relative), include name: the included file, repo-relative (its folder, then the
  # bgfx shader folder, then the shared Universal folder; the same order as -i)
  local from="$1" name="$2" candidate
  for candidate in "$(dirname "$repo/$from")/$name" "$shaders/$name" "$shared/$name" "$shaders/universal/$name"; do
    if [[ -f "$candidate" ]]; then
      candidate="$(cd "$(dirname "$candidate")" && pwd -P)/$(basename "$candidate")"
      echo "${candidate#"$repo"/}"
      return
    fi
  done
  echo "error: $from includes $name, which was not found" >&2
  exit 1
}

includes_of() { # file (repo-relative): its local #include "..." files, recursively, repo-relative
  local file="$1" inc target
  for inc in $(sed -n 's/^[[:space:]]*#include[[:space:]]*"\([^"]*\)".*/\1/p' "$repo/$file"); do
    target="$(resolve "$file" "$inc")"
    echo "$target"
    includes_of "$target"
  done
}

write_lock() {
  local out src stage vdef defs
  {
    echo "# SHA-256 of every Metal shader input and output (tools/shaders/metal-shaders.sh compile writes this)."
    echo "# Verify with: tools/shaders/metal-shaders.sh lock   (paths relative to the repository root)"
    {
      while read -r out src stage vdef defs; do
        echo "$rel_shaders/$src"; echo "$rel_shaders/$vdef"; includes_of "$rel_shaders/$src"; echo "$rel_shaders/$out"
      done < <(entries)
    } | sort -u | while read -r rel; do
      (cd "$repo" && shasum -a 256 "$rel")
    done
  } >"$lockfile"
}

case "${1:-}" in
  compile)
    need_shaderc
    logs="$(mktemp -d)"
    trap 'rm -rf "$logs"' EXIT
    compile_into "$shaders" "$logs"
    write_lock
    echo "compiled $(entries | wc -l | tr -d ' ') shaders; wrote tools/shaders/metal-shaders.lock"
    ;;
  check)
    need_shaderc
    tmp="$(mktemp -d)"
    trap 'rm -rf "$tmp"' EXIT
    status=0
    mkdir -p "$tmp/logs"
    compile_into "$tmp" "$tmp/logs" || status=1
    while read -r out src stage vdef defs; do
      if cmp -s "$shaders/$out" "$tmp/$out"; then echo "identical  $out"; else echo "DIFFERENT  $out"; status=1; fi
    done < <(entries)
    exit $status
    ;;
  lock)
    (cd "$repo" && grep -v '^#' "$lockfile" | shasum -a 256 -c --quiet) && echo "lock ok: $(grep -vc '^#' "$lockfile") files"
    ;;
  *)
    sed -n '2,13p' "$0" | sed 's/^# \{0,1\}//'
    exit 2
    ;;
esac
