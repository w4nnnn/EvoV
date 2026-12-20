using System;
using System.Collections.Generic;
using EvoV.Diagnostics;
using EvoV.GameBridge;
using GTA;

namespace EvoV.Minigames
{
    /// <summary>
    /// Supported player ped animation presets for interactive minigames.
    /// </summary>
    public enum MinigameAnimKind
    {
        None = 0,
        RegisterForce = 1,
        SafeCrack = 2
    }

    /// <summary>
    /// Safely streams, maintains, and tears down looping ped animations for active
    /// minigames (register forcing / cash grab and kneeling safe dial cracking).
    /// Always checks <c>DOES_ANIM_DICT_EXIST</c> before streaming, falls back cleanly
    /// if a dictionary is unavailable, and guarantees clean stop/unload on completion,
    /// cancel, death, vehicle entry, or script abort.
    /// </summary>
    internal sealed class MinigamePedAnimator : IDisposable
    {
        private const string ComponentName = "MinigamePedAnimator";
        private const int AnimPlayingFlag = 3;
        private const int AnimLoopFlag = 1;

        private readonly struct AnimClipSpec
        {
            public AnimClipSpec(string dict, string clip)
            {
                Dict = dict;
                Clip = clip;
            }

            public string Dict { get; }
            public string Clip { get; }
        }

        // Primary + fallback vanilla GTA V animation dictionaries.
        private static readonly AnimClipSpec[] RegisterSpecs =
        {
            new AnimClipSpec("oddjobs@shop_robbery@rob_till", "loop"),
            new AnimClipSpec("anim@heists@ornate_bank@grab_cash", "grab"),
            new AnimClipSpec("amb@prop_human_atm@male@idle_a", "idle_a")
        };

        private static readonly AnimClipSpec[] SafeCrackSpecs =
        {
            new AnimClipSpec("mini@safe_cracking", "idle_base"),
            new AnimClipSpec("amb@medic@standing@kneel@base", "base")
        };

        private readonly EvoVLogger _logger;
        private readonly Dictionary<string, bool> _dictExistsCache =
            new Dictionary<string, bool>(StringComparer.OrdinalIgnoreCase);

        private MinigameAnimKind _activeKind = MinigameAnimKind.None;
        private string _activeDict;
        private string _activeClip;
        private bool _dictRequested;
        private int _animatedPedHandle;

        public MinigamePedAnimator(EvoVLogger logger = null)
        {
            _logger = logger;
        }

        public MinigameAnimKind ActiveKind => _activeKind;

        /// <summary>
        /// Begins (or keeps running) the requested minigame animation on <paramref name="playerPed"/>.
        /// Non-blocking: requests the animation dictionary and plays as soon as it finishes loading.
        /// </summary>
        public void Maintain(Ped playerPed, MinigameAnimKind kind)
        {
            if (kind == MinigameAnimKind.None)
            {
                Stop(playerPed);
                return;
            }

            if (playerPed == null || !playerPed.Exists() || playerPed.IsDead || playerPed.IsRagdoll || playerPed.IsInVehicle())
            {
                Stop(playerPed);
                return;
            }

            if (_activeKind != kind || _animatedPedHandle != playerPed.Handle)
            {
                Stop(playerPed);
                if (!TrySelectClip(kind, out string dict, out string clip))
                {
                    return;
                }

                _activeKind = kind;
                _activeDict = dict;
                _activeClip = clip;
                _animatedPedHandle = playerPed.Handle;
                _dictRequested = false;
            }

            if (string.IsNullOrEmpty(_activeDict) || string.IsNullOrEmpty(_activeClip))
            {
                return;
            }

            if (!EvoVNatives.HasAnimDictLoaded(_activeDict))
            {
                if (!_dictRequested)
                {
                    EvoVNatives.RequestAnimDict(_activeDict);
                    _dictRequested = true;
                }

                return;
            }

            if (!EvoVNatives.IsEntityPlayingAnim(playerPed.Handle, _activeDict, _activeClip, AnimPlayingFlag))
            {
                EvoVNatives.TaskPlayAnim(
                    playerPed.Handle,
                    _activeDict,
                    _activeClip,
                    4.0f,
                    -4.0f,
                    -1,
                    AnimLoopFlag);
            }
        }

        /// <summary>
        /// Cleanly stops any active minigame animation on the player ped and releases the
        /// streamed animation dictionary.
        /// </summary>
        public void Stop(Ped playerPed = null)
        {
            if (_activeKind == MinigameAnimKind.None && string.IsNullOrEmpty(_activeDict))
            {
                return;
            }

            try
            {
                int handle = 0;
                if (playerPed != null && playerPed.Exists())
                {
                    handle = playerPed.Handle;
                }
                else if (_animatedPedHandle != 0)
                {
                    Ped tracked = Entity.FromHandle(_animatedPedHandle) as Ped;
                    if (tracked != null && tracked.Exists())
                    {
                        handle = tracked.Handle;
                    }
                }

                if (handle != 0 && !string.IsNullOrEmpty(_activeDict) && !string.IsNullOrEmpty(_activeClip))
                {
                    if (EvoVNatives.IsEntityPlayingAnim(handle, _activeDict, _activeClip, AnimPlayingFlag))
                    {
                        EvoVNatives.StopAnimTask(handle, _activeDict, _activeClip, -4.0f);
                        EvoVNatives.ClearPedTasks(handle);
                    }
                }

                if (_dictRequested && !string.IsNullOrEmpty(_activeDict))
                {
                    EvoVNatives.RemoveAnimDict(_activeDict);
                }
            }
            catch (Exception ex)
            {
                _logger?.Debug(ComponentName, $"Ignored cleanup error stopping minigame anim: {ex.Message}");
            }
            finally
            {
                _activeKind = MinigameAnimKind.None;
                _activeDict = null;
                _activeClip = null;
                _dictRequested = false;
                _animatedPedHandle = 0;
            }
        }

        public void Dispose()
        {
            Stop(Game.Player?.Character);
        }

        private bool TrySelectClip(MinigameAnimKind kind, out string dict, out string clip)
        {
            AnimClipSpec[] candidates = kind == MinigameAnimKind.SafeCrack ? SafeCrackSpecs : RegisterSpecs;
            for (int i = 0; i < candidates.Length; i++)
            {
                AnimClipSpec spec = candidates[i];
                if (DoesDictExistCached(spec.Dict))
                {
                    dict = spec.Dict;
                    clip = spec.Clip;
                    return true;
                }
            }

            dict = null;
            clip = null;
            return false;
        }

        private bool DoesDictExistCached(string dict)
        {
            if (string.IsNullOrEmpty(dict))
            {
                return false;
            }

            if (!_dictExistsCache.TryGetValue(dict, out bool exists))
            {
                exists = EvoVNatives.DoesAnimDictExist(dict);
                _dictExistsCache[dict] = exists;
            }

            return exists;
        }
    }
}
