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

            if (!busy && PlayerWeaponAnimSpec.ShouldPlayDraw(_lastWeaponHash, currentHash))
            {
                StartDraw(player, nowMs);
            }

            if (_drawPlaying)
            {
                UpdateDrawReveal(player, nowMs);
            }

            if (busy)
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

            // Hide the weapon for the first ~100 ms so the pistol appears to be pulled
            // from the holster instead of snapping into the hand.
            EvoVNatives.SetPedCurrentWeaponVisible(player.Handle, false, true, false, false);
            _weaponHiddenForDraw = true;

            player.Task.PlayAnimation(
                PlayerWeaponAnimSpec.DrawAnimDict,
                PlayerWeaponAnimSpec.DrawAnimClip,
                PlayerWeaponAnimSpec.DrawBlendIn,
                PlayerWeaponAnimSpec.DrawBlendOut,
                PlayerWeaponAnimSpec.DrawDurationMs,
                (AnimationFlags)PlayerWeaponAnimSpec.DrawAnimFlag,
                PlayerWeaponAnimSpec.DrawPlaybackRate);

            _drawStartedAtMs = nowMs;
            _drawPlaying = true;
        }

        private void UpdateDrawReveal(Ped player, long nowMs)
        {
            if (_weaponHiddenForDraw &&
                nowMs - _drawStartedAtMs >= PlayerWeaponAnimSpec.WeaponRevealDelayMs)
            {
                EvoVNatives.SetPedCurrentWeaponVisible(player.Handle, true, false, false, false);
                _weaponHiddenForDraw = false;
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
                if (!_aimPlaying &&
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
                return !knownMissing;
            }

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

            if (!EvoVNatives.HasAnimDictLoaded(dict))
            {
                EvoVNatives.RequestAnimDict(dict);
            }

            return true;
        }
    }
}
