# Metal shader toolchain

Wisko's bgfx shaders (`Engine/Rendering/Backend/Bgfx/Shaders/*.sc`) are compiled offline into Metal binaries
(`compiled/metal/*.bin`). The engine embeds those binaries. A bgfx Metal binary carries **MSL source text**, which the
Metal driver compiles when the program is created. So the toolchain needs only bgfx's `shaderc`, not Xcode's `metal`
compiler.

| File | Purpose |
|---|---|
| `metal-shaders.txt` | **The one list of Metal shaders**: output, source, stage, varying definition, defines. Every `compiled/metal/*.bin` is listed exactly once. |
| `metal-shaders.lock` | SHA-256 of every source, local include, varying definition and binary, written by `metal-shaders.sh compile`. |
| `build-shaderc.sh` | Builds `shaderc` from the commits pinned in `ThirdParty/bgfx/VERSION.txt`, in a cache outside the repository (default `~/Library/Caches/Wisko/shaderc`). |
| `metal-shaders.sh` | `compile` (and re-lock), `check` (recompile into a temporary folder and compare byte for byte) and `lock` (verify the lock; no shaderc needed). |
| `../Wisko.MetalShaderProbe` | Compiles every embedded MSL text with the Metal driver directly and times it; checks that a broken source is refused with an error. Not part of `Wisko.sln`. |

The headless test runner checks the list, the embedded binaries and the lock on every OS without shaderc, in the
section "Shader toolchain: Metal shader list, embedded binaries and lock". It also checks the GLSL the Universal renderer
sends to the OpenGL driver against `Tests/Wisko.Tests/Golden/universal-glsl.sha256`, in "Shader toolchain: Universal
GLSL".

## Requirements

- macOS on Apple silicon.
- git and make.
- The Xcode **Command Line Tools** (clang). Full Xcode is not needed.
- About 400 MB for the bgfx, bx and bimg sources, and about 2 GB for the build tree.

## Editing a shader

```sh
tools/shaders/build-shaderc.sh                  # once; prints the shaderc path
tools/shaders/metal-shaders.sh compile          # recompiles every listed shader and rewrites the lock
tools/shaders/metal-shaders.sh check            # optional: proves the committed binaries match the sources
```

Commit the `.sc` change together with the new `.bin` files and `metal-shaders.lock`.

The lock fails for any edited source until it is recompiled, even when the change leaves the binary identical. A new
shader gets a line in `metal-shaders.txt`, and any `compiled/metal/*.bin` not listed fails the headless check.

## Recorded toolchain (2026-11-21, Universal Graphics M0)

| | |
|---|---|
| Sources | bgfx `abf165d8`, bx `74adb687`, bimg `8fc52fdd` (the same commits as `libbgfx.dylib`) |
| Build machine | Apple M5 Pro, macOS 26.5.2, Command Line Tools 26.6 (Apple clang 21.0.0, SDK 26.5); `MACOSX_DEPLOYMENT_TARGET=14.0`; no Xcode |
| Build | `genie --with-tools --gcc=osx-arm64 gmake`; `make … config=release shaderc`. 0 errors; 21 warnings, all in bgfx's third-party code |
| shaderc | version 1.19.163; SHA-256 `cc58aea41045ad1dbe389a617275c58438cdb3a033675d5243542e58d296a0aa`. The binary itself is not byte-reproducible across toolchains, so this hash is a record, not a requirement |
| **Output** | **all 14 committed binaries rebuild byte-identical** (`metal-shaders.sh check`) |

## Start-up cost of Metal shaders (`Wisko.MetalShaderProbe`, same Mac, 2026-11-21)

The Metal driver compiles each program's MSL when it is created. macOS keeps a per-user cache of compiled shaders.

| Case | 14 Classic shaders (5.8 KB to 41 KB of MSL in total) |
|---|---|
| First compile of a source the cache has never seen (4 runs, unique comment per run) | 206-242 ms in total; 2.5-43 ms per shader |
| A later process compiling the shipped text (cache warm; 2 runs) | 0.5-1.2 ms in total |
| Repeat within the same process | 0.2-0.3 ms in total |

**Other measured facts:**
- **Default compile options:** `fastMathEnabled = true`, `mathMode = 2` (fast), language version 3.2. bgfx passes nil
  options, so these are what Wisko's shaders get.
- **Broken MSL is refused with the compiler's message** (`program_source:29:1: error: expected unqualified-id`), and
  the process keeps running.
- **`recommendedMaxWorkingSetSize`** is readable: 18,186 MB on this 24 GB Mac. The M6 memory budget uses it.

## Universal renderer on Metal (M2)

The Universal renderer's Metal shaders live in `Engine/Rendering/Backend/Bgfx/Shaders/universal/` and are listed in the
same manifest (16 binaries in M2: surface, full-screen, sky, composite, depth copy, depth, gameplay outline, environment
prefilter, BRDF table, with their `DIRECT_OUTPUT` / `DISTANCE_DEPTH` variants). They include the shading library both
backends share (`Engine/Rendering/Universal/Shaders/shared/*.glsl`), so `metal-shaders.sh` adds that folder to the include
path and the lock records it.

**The pinned shaderc parses bgfx shaders for Metal through glslang's HLSL front end.** Shared code therefore stays in
the intersection of GLSL 330 and bgfx's HLSL dialect: no GLSL array constructors (a lint rule checks it), helper
functions take varyings as parameters, and NaN tests are avoided (Metal compiles with fast math).

At run time the engine compiles every Universal Metal shader with Metal itself (`MetalGpu.Validate`) before bgfx sees
it: a shader Metal refuses makes the session draw Classic with the compiler's message, instead of a bgfx fatal error.

| Case | 16 Universal shaders (M2) |
|---|---|
| First start after the shaders changed (Metal cache cold) | 495 ms validation, 499 ms in total |
| Later starts (cache warm) | 0-10 ms, plus the 16x16 start-up self-test (about 60 ms) |
