# `libs/legacy/` — Reference assemblies for the Legacy (SHVDN3) build

This folder holds the assemblies used only by the **Legacy** edition build
(`./tools/build.sh legacy`, or `-p:Edition=Legacy`).

The Enhanced build does **not** use these files. It uses `libs/ScriptHookVDotNet3.dll`
and `libs/LemonUI.SHVDN3.dll`.

> **Do not** copy the Enhanced `ScriptHookVDotNet3.dll` / `LemonUI.SHVDN3.dll` into this
> folder. The Enhanced (SHVDNE) assemblies are a different API surface and will not
> produce a working Legacy plugin. Place the genuine Legacy builds listed below.

## Required files (exact names)

| File | Required version / source |
|---|---|
| `libs/legacy/ScriptHookVDotNet3.dll` | ScriptHookVDotNet (nightly) `v3.7.0-nightly.212`. |
| `libs/legacy/LemonUI.SHVDN3.dll` | LemonUI `v2.2` SHVDN3 build. |

Both files must be placed exactly at the paths above (same folder as this README).

## Pinned provenance (verified 2026-12-13)

### ScriptHookVDotNet3 (nightly)

- Version: **`v3.7.0-nightly.212`**
- Source: <https://github.com/scripthookvdotnet/scripthookvdotnet-nightly/releases/download/v3.7.0-nightly.212/ScriptHookVDotNet-v3.7.0-nightly.212.zip>
- Zip size: `15,205,941` bytes
- Zip sha256: `551aa6a077394d6cbc900329f4d263ded8097fdfeb0ecfe079bcbc5c72b7b92b`
- `ScriptHookVDotNet3.dll` size: `1,437,184` bytes
- `ScriptHookVDotNet3.dll` sha256: `3794044faa153a6f963f06974025ac16cfe66e61539131df6c875b5280b37751`

### LemonUI (SHVDN3)

- Version: **`v2.2`**
- Source: <https://github.com/LemonUIbyLemon/LemonUI/releases/download/v2.2/LemonUI.zip>
- Zip size: `1,403,792` bytes
- Zip sha256: `ef95724eaa3389f02d44a4c87bd9b21e4626ebf34201167b0abeba84ef810ed6`
- `SHVDN3/LemonUI.SHVDN3.dll` size: `103,936` bytes
- `SHVDN3/LemonUI.SHVDN3.dll` sha256: `b52ef80136152ed7afdf335bd4ff16183977c8e27223aaf5c94a8c16e62e1aeb`

Upstream docs saved under `context/legacy/` (`SHVDN3-README.md`, `LemonUI-README.md`,
`ScriptHookV.md`).

## Runtime file list (not committed — deployment only)

Reference assembles above are compile-time only (`<Private>false</Private>` in the csproj).
At runtime the game needs the following, split by location:

**Game root** (where `GTA5.exe` lives), from the SHVDN nightly zip:
- `ScriptHookV.dll` (from the ScriptHookV package, not the SHVDN zip)
- `dinput8.dll` (ASI loader, from the ScriptHookV package)
- `ScriptHookVDotNet.asi` (loader)
- `ScriptHookVDotNet.dll`
- `ScriptHookVDotNet.ini`
- `ScriptHookVDotNet3.dll`

**`scripts/` folder** (next to the game root):
- `LemonUI.SHVDN3.dll`
- `EvoV.dll` (built by `./tools/build.sh legacy`)

## Why the Legacy build fails until these exist

`src/EvoV/EvoV.csproj` validates the selected edition's reference DLLs before it
resolves references. If either file above is missing, the build stops immediately
with a clear `EvoV:` MSBuild error naming the missing path, instead of a cryptic
wall of `CS0246` / missing-reference errors.

## Game build compatibility

- **Legacy** GTA V build `1.0.3889.0` is supported by ScriptHookV + SHVDN3.
- **Enhanced** GTA V build `1.0.1158.13` is supported by ScriptHookV + SHVDNE.
- **Enhanced** GTA V build `1.0.1158.16` is **not** supported by ScriptHookV yet.
