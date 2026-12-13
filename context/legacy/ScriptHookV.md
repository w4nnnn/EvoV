# ScriptHookV (AB Software Development) — reference notes

- Source: <http://www.dev-c.com/gtav/scripthookv/>
- Retrieved: 2026-12-13
- Current version: `v3889.0 / 1158.13`
- Supported game patches: `1.0.3889.0` (Legacy) and `1.0.1158.13` (Enhanced)
- Download package: `ScriptHookV_3889.0_1158.13.zip`
- SDK: `ScriptHookV_SDK_1.0.617.1a.zip`

## Notes for EvoV

- ScriptHookV is the native runtime that SHVDN3 (Legacy) and SHVDNE (Enhanced) load on top of.
- The Legacy edition targets GTA V `1.0.3889.0`, which this ScriptHookV build supports.
- When the game updates, only `ScriptHookV.dll` needs updating for scripts to load again.
- ASI plugins require the ASI loader (`dinput8.dll`). Remove any old `dsound.dll` loader.
