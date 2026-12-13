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
| `libs/legacy/ScriptHookVDotNet3.dll` | **ScriptHookVDotNet (nightly) `v3.7.0-nightly.212` or newer.** Get the SHVDN3 build from the official `scripthookvdotnet-nightly` releases: <https://github.com/scripthookvdotnet/scripthookvdotnet-nightly/releases>. Use the `ScriptHookVDotNet3.dll` from that package. |
| `libs/legacy/LemonUI.SHVDN3.dll` | **LemonUI `v2.2` SHVDN3 build.** Get it from the official LemonUI releases: <https://github.com/LemonUIbyLemon/LemonUI/releases>. Use the `LemonUI.SHVDN3.dll` from the SHVDN3 package. |

Both files must be placed exactly at the paths above (same folder as this README).

## Why the Legacy build fails until these exist

`src/EvoV/EvoV.csproj` validates the selected edition's reference DLLs before it
resolves references. If either file above is missing, the build stops immediately
with a clear `EvoV:` MSBuild error naming the missing path, instead of a cryptic
wall of `CS0246` / missing-reference errors.

## Game build compatibility

- **Legacy** GTA V build `1.0.3889.0` is supported by ScriptHookV + SHVDN3.
- **Enhanced** GTA V build `1.0.1158.13` is supported by ScriptHookV + SHVDNE.
- **Enhanced** GTA V build `1.0.1158.16` is **not** supported by ScriptHookV yet.
