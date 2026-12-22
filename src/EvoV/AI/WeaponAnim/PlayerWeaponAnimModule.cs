using System;
using System.Collections.Generic;
using EvoV.Core;
using EvoV.Diagnostics;
using EvoV.GameBridge;
using GTA;
using GTA.Native;

namespace EvoV.AI
{
    /// <summary>
    /// Player weapon draw + aim-hold animations, adapted from the design of
    /// Andyyy7666/WeaponAnimationMenuV2 (FiveM Lua; patterns only, no code copied).
    /// One-shot draw when the player equips a pistol; a looped upper-body aim-hold
    /// pose while the player free-aims a pistol. Vanilla base-game dicts only; every
    /// dict is runtime-gated so a missing dictionary degrades to no animation.
    /// Pure decisions live in <see cref="PlayerWeaponAnimSpec"/>; this class only
    /// binds them to the game runtime.
    /// </summary>
    public sealed class PlayerWeaponAnimModule : IEvoVModule
    {
        private const string ModuleName = "PlayerWeaponAnim";

        // Explicit (dict, clip) pairs occupying the player upper-body scripted slot alongside
        // the weapon clips (extortion robbery grab, draw, aim). IS_ENTITY_PLAYING_ANIM requires
        // a concrete clip name, not a dictionary wildcard.
        private static readonly (string Dict, string Clip)[] PlayerScriptedClips =
        {
            (NpcSurrenderAnimSpec.SurrenderAnimDict, NpcSurrenderAnimSpec.PlayerRobberyAnim),
            (PlayerWeaponAnimSpec.DrawAnimDict, PlayerWeaponAnimSpec.DrawAnimClip),
            (PlayerWeaponAnimSpec.AimAnimDict, PlayerWeaponAnimSpec.AimAnimClip)
        };

        private readonly EvoVLogger _logger;
        private readonly Func<bool> _isPlayerBusy;

        private readonly Dictionary<string, bool> _dictExistence = new Dictionary<string, bool>();
        private readonly Dictionary<string, bool> _dictMissingLogged = new Dictionary<string, bool>();

        private uint _lastWeaponHash;
        private long _drawStartedAtMs;
        private bool _drawPlaying;
        private bool _weaponHiddenForDraw;
        private bool _aimPlaying;

        /// <param name="logger">
        /// Optional logger; module-bound native calls degrade to no-ops when missing.
        /// </param>
        /// <param name="isPlayerBusy">
        /// Guard hook consulted before any animation fires; returns true when the player
        /// is in a vehicle, swimming, climbing, carrying a body, in combat, or otherwise
        /// performing an action whose tasks must not be touched. Null means never busy.
        /// </param>
        public PlayerWeaponAnimModule(EvoVLogger logger = null, Func<bool> isPlayerBusy = null)
        {
            _logger = logger;
            _isPlayerBusy = isPlayerBusy;
        }

        public string Name => ModuleName;

        /// <summary>Weapon poll cadence; ~100 ms matches the reference tick pattern.</summary>
        public int IntervalMs => 100;

        public void OnSandboxEnter()
        {
            ResetState();
        }

        public void OnSandboxExit()
        {
            ResetState();
        }

        public void Update(long nowMs)
        {
            Ped player = Game.Player?.Character;
            if (player == null || !player.Exists() || player.IsDead)
            {
                return;
            }

            uint currentHash = GetCurrentWeaponHash(player);
            bool busy = _isPlayerBusy != null && _isPlayerBusy();
            bool scriptedBusy = !busy && IsPlayerScriptedAnimBusy(player);

            if (!busy && !scriptedBusy &&
                PlayerWeaponAnimSpec.ShouldPlayDraw(_lastWeaponHash, currentHash))
            {
                StartDraw(player, nowMs);
            }

            if (_drawPlaying)
            {
                // Reveal runs regardless of later busy state so the weapon is never
                // left invisible after a draw attempt.
                UpdateDrawReveal(player, nowMs);
            }

            if (busy || scriptedBusy)
            {
                StopAimHold(player);
            }
            else
            {
                bool aiming = EvoVNatives.IsPlayerFreeAiming(Game.Player.Handle);
                UpdateAimHold(player, aiming, currentHash);
            }

            _lastWeaponHash = currentHash;
        }

        private void StartDraw(Ped player, long nowMs)
        {
            if (!EnsureDictLoaded(PlayerWeaponAnimSpec.DrawAnimDict, PlayerWeaponAnimSpec.DrawAnimClip))
            {
                return;
            }

            // Flag the draw as playing before hiding so the +100 ms reveal always runs,
            // even if PlayAnimation throws or is skipped this tick.
            _drawStartedAtMs = nowMs;
            _drawPlaying = true;

            // Hide the weapon for the first ~100 ms so the pistol appears to be pulled
            // from the holster instead of snapping into the hand.
            EvoVNatives.SetPedCurrentWeaponVisible(player.Handle, false, true, false, false);
            _weaponHiddenForDraw = true;

            try
            {
                player.Task.PlayAnimation(
                    PlayerWeaponAnimSpec.DrawAnimDict,
                    PlayerWeaponAnimSpec.DrawAnimClip,
                    PlayerWeaponAnimSpec.DrawBlendIn,
                    PlayerWeaponAnimSpec.DrawBlendOut,
                    PlayerWeaponAnimSpec.DrawDurationMs,
                    (AnimationFlags)PlayerWeaponAnimSpec.DrawAnimFlag,
                    PlayerWeaponAnimSpec.DrawPlaybackRate);
            }
            catch (Exception ex)
            {
                // Never leave the pistol invisible if the draw could not fire.
                _logger?.Warn(ModuleName, "Weapon draw animation failed; revealing weapon. " + ex.Message);
                RevealWeapon(player);
            }
        }

        private void RevealWeapon(Ped player)
        {
            EvoVNatives.SetPedCurrentWeaponVisible(player.Handle, true, false, false, false);
            _weaponHiddenForDraw = false;
        }

        private void UpdateDrawReveal(Ped player, long nowMs)
        {
            if (_weaponHiddenForDraw &&
                nowMs - _drawStartedAtMs >= PlayerWeaponAnimSpec.WeaponRevealDelayMs)
            {
                RevealWeapon(player);
            }

            // One-shot: the draw plays once per equip. Once the ~400-600 ms window has
            // run we stop tracking it; firing/aiming overrides the clip naturally.
            if (nowMs - _drawStartedAtMs >= PlayerWeaponAnimSpec.DrawWindowMs)
            {
                _drawPlaying = false;
            }
        }

        private void UpdateAimHold(Ped player, bool aiming, uint weaponHash)
        {
            if (PlayerWeaponAnimSpec.ShouldPlayAimHold(aiming, weaponHash))
            {
                // While a shared upper-body clip is playing (robbery grab, draw), do not
                // re-fire the aim-hold. _aimPlaying stays false so once the slot frees the
                // next tick re-fires cleanly; if the aim pose was replaced mid-hold the
                // same check re-fires it here.
                if ((!_aimPlaying || !IsAimClipPlaying(player)) &&
                    EnsureDictLoaded(PlayerWeaponAnimSpec.AimAnimDict, PlayerWeaponAnimSpec.AimAnimClip))
                {
                    player.Task.PlayAnimation(
                        PlayerWeaponAnimSpec.AimAnimDict,
                        PlayerWeaponAnimSpec.AimAnimClip,
                        PlayerWeaponAnimSpec.AimBlendIn,
                        PlayerWeaponAnimSpec.AimBlendOut,
                        PlayerWeaponAnimSpec.AimDurationMs,
                        (AnimationFlags)PlayerWeaponAnimSpec.AimAnimFlag,
                        PlayerWeaponAnimSpec.AimPlaybackRate);
                    _aimPlaying = true;
                }
            }
            else if (_aimPlaying)
            {
                StopAimHold(player);
            }
        }

        private bool IsAimClipPlaying(Ped player)
        {
            return player != null && player.Exists() &&
                   EvoVNatives.IsEntityPlayingAnim(
                       player.Handle,
                       PlayerWeaponAnimSpec.AimAnimDict,
                       PlayerWeaponAnimSpec.AimAnimClip,
                       3);
        }

        private void StopAimHold(Ped player)
        {
            if (!_aimPlaying)
            {
                return;
            }

            // Blend out only the scripted anim task, never ClearPedTasks (the player may
            // be in combat or mid-action even when this module thinks it is idle).
            EvoVNatives.StopAnimTask(
                player.Handle,
                PlayerWeaponAnimSpec.AimAnimDict,
                PlayerWeaponAnimSpec.AimAnimClip,
                PlayerWeaponAnimSpec.AimBlendOut);
            _aimPlaying = false;
        }

        private void ResetState()
        {
            _lastWeaponHash = 0;
            _drawPlaying = false;
            _weaponHiddenForDraw = false;
            _aimPlaying = false;
            _dictExistence.Clear();
            _dictMissingLogged.Clear();

            Ped player = Game.Player?.Character;
            if (player != null && player.Exists())
            {
                // Belt and braces: never leave the weapon invisible after a profile switch.
                EvoVNatives.SetPedCurrentWeaponVisible(player.Handle, true, false, false, false);
            }
        }

        /// <summary>
        /// Returns true when the ped is currently playing a scripted upper-body clip from
        /// any known shared dict (extortion robbery, draw, aim). Used to avoid slot
        /// contention with the weapon draw/aim clips.
        /// </summary>
        private static bool IsPlayerScriptedAnimBusy(Ped player)
        {
            if (player == null || !player.Exists())
            {
                return false;
            }

            bool anyPlaying = false;
            for (int i = 0; i < PlayerScriptedClips.Length; i++)
            {
                if (EvoVNatives.IsEntityPlayingAnim(
                    player.Handle,
                    PlayerScriptedClips[i].Dict,
                    PlayerScriptedClips[i].Clip,
                    3))
                {
                    anyPlaying = true;
                    break;
                }
            }

            return PlayerWeaponAnimSpec.IsPlayerScriptedAnimBusy(true, anyPlaying);
        }

        private static uint GetCurrentWeaponHash(Ped player)
        {
            Weapon current = player.Weapons?.Current;
            if (current == null)
            {
                return 0;
            }

            return unchecked((uint)current.Hash);
        }

        /// <summary>
        /// Runtime gate: existence check, then streaming request. A dictionary that does
        /// not exist is cached as missing and logged once; a known-good dictionary that
        /// is still streaming is re-requested each call. Missing dictionaries = no anim.
        /// </summary>
        private bool EnsureDictLoaded(string dict, string clip)
        {
            if (string.IsNullOrEmpty(dict))
            {
                return false;
            }

            if (_dictExistence.TryGetValue(dict, out bool knownMissing))
            {
                // Missing dicts never load; known-existing dicts still need a per-call
                // streamed check below, so fall through rather than returning early.
                if (knownMissing)
                {
                    return false;
                }
            }
            else
            {
                bool exists = EvoVNatives.DoesAnimDictExist(dict);
                if (!exists)
                {
                    _dictExistence[dict] = false;
                    if (!_dictMissingLogged.ContainsKey(dict))
                    {
                        _dictMissingLogged[dict] = true;
                        _logger?.Warn(
                            ModuleName,
                            $"Animation dictionary '{dict}' (clip '{clip}') is unavailable; weapon draw/aim anims disabled.");
                    }

                    return false;
                }

                _dictExistence[dict] = true;
            }

            // Only report loaded when the dict has actually streamed. While it is still
            // streaming, request it again and return false so this tick skips the draw
            // instead of blocking the shared script thread inside PlayAnimation's
            // internal wait loop. The next 100 ms tick retries.
            if (!EvoVNatives.HasAnimDictLoaded(dict))
            {
                EvoVNatives.RequestAnimDict(dict);
                return false;
            }

            return true;
        }
    }
}
