using System;
using System.Collections.Generic;
using GTA;
using EvoV.Core;
using EvoV.Diagnostics;
using EvoV.GameBridge;

namespace EvoV.Sandbox
{
    /// <summary>
    /// Isolates Sandbox freemode from Story Mode switches, mission triggers, vanilla shops, autosaves, blips, and restarts.
    /// </summary>
    public sealed class StoryIsolationModule : IEvoVModule
    {
        private const string ModuleName = "StoryIsolation";
        private const long SweepIntervalMs = 500;
        private const long BlipSweepIntervalMs = 2500;
        private const int PlayerControlGroup = 0;

        private static readonly Control[] CharacterSwitchControls =
        {
            Control.CharacterWheel,
            Control.SelectCharacterMichael,
            Control.SelectCharacterFranklin,
            Control.SelectCharacterTrevor,
            Control.SelectCharacterMultiplayer
        };

        private struct ScriptTarget
        {
            public ScriptTarget(string name, uint hash)
            {
                Name = name;
                Hash = hash;
            }

            public string Name { get; }

            public uint Hash { get; }
        }

        private readonly EvoVConfig _config;
        private readonly EvoVLogger _logger;
        private readonly Func<bool> _allowNaturalWanted;
        private readonly Func<int, bool> _isProtectedBlipHandle;
        private readonly ScriptTarget[] _scriptTargets;
        private readonly Dictionary<int, int> _hiddenBlipDisplays = new Dictionary<int, int>();

        private readonly HashSet<string> _loggedTerminated = new HashSet<string>();

        private bool _hasSwept;
        private long _lastSweepMs;
        private bool _hasSweptBlips;
        private long _lastBlipSweepMs;

        public StoryIsolationModule(
            EvoVConfig config,
            EvoVLogger logger = null,
            Func<bool> allowNaturalWanted = null,
            Func<int, bool> isProtectedBlipHandle = null)
        {
            _config = config ?? throw new ArgumentNullException(nameof(config));
            _logger = logger;
            _allowNaturalWanted = allowNaturalWanted;
            _isProtectedBlipHandle = isProtectedBlipHandle;
            _scriptTargets = BuildScriptTargets();
        }

        public string Name => ModuleName;

        public int IntervalMs => 0;

        public void OnSandboxEnter()
        {
            _hasSwept = false;
            _lastSweepMs = 0;
            _hasSweptBlips = false;
            _lastBlipSweepMs = 0;
            _hiddenBlipDisplays.Clear();

            SuppressDeathArrestRestart();
            EvoVNatives.ClearCodeRequestedAutosave();
            EvoVNatives.SetMinimapHideFow(true);
            ApplyWantedPolicy();

            _logger?.Info(ModuleName, "Story Mode isolation activated.");
        }

        public void OnSandboxExit()
        {
            RestoreDeathArrestRestart();
            EvoVNatives.SetRandomEventFlag(true);
            EvoVNatives.SetMaxWantedLevel(5);
            EvoVNatives.SetMinimapHideFow(false);
            RestoreHiddenBlips();

            _hasSwept = false;
            _lastSweepMs = 0;

            _logger?.Info(ModuleName, "Story Mode isolation released.");
        }

        public void Update(long nowMs)
        {
            RunPerFrameIsolation();

            if (!_hasSwept || nowMs < _lastSweepMs || nowMs - _lastSweepMs >= SweepIntervalMs)
            {
                _hasSwept = true;
                _lastSweepMs = nowMs;
                RunPeriodicSweep(nowMs);
            }
        }

        private static ScriptTarget[] BuildScriptTargets()
        {
            IReadOnlyList<string> scripts = StoryScriptCatalog.TerminatedStoryScripts;
            var targets = new List<ScriptTarget>(scripts.Count);

            for (int i = 0; i < scripts.Count; i++)
            {
                string name = scripts[i];
                if (StoryScriptCatalog.IsSafeToTerminate(name))
                {
                    targets.Add(new ScriptTarget(name, StringHash.AtStringHashUtf8(name)));
                }
            }

            return targets.ToArray();
        }

        private static void RunPerFrameIsolation()
        {
            for (int i = 0; i < CharacterSwitchControls.Length; i++)
            {
                EvoVNatives.DisableControlAction(PlayerControlGroup, (int)CharacterSwitchControls[i], true);
            }

            if (EvoVNatives.IsPlayerSwitchInProgress())
            {
                EvoVNatives.StopPlayerSwitch();
            }

            EvoVNatives.ClearCodeRequestedAutosave();
            SuppressDeathArrestRestart();
        }

        private void RunPeriodicSweep(long nowMs)
        {
            EvoVNatives.SetMissionFlag(false);
            EvoVNatives.SetRandomEventFlag(false);

            TerminateStoryScripts();
            if (!_hasSweptBlips || nowMs < _lastBlipSweepMs || nowMs - _lastBlipSweepMs >= BlipSweepIntervalMs)
            {
                _hasSweptBlips = true;
                _lastBlipSweepMs = nowMs;
                HideStoryBlips();
            }

            EvoVNatives.SetMinimapHideFow(true);
            ApplyWantedPolicy();
        }

        private void TerminateStoryScripts()
        {
            for (int i = 0; i < _scriptTargets.Length; i++)
            {
                ScriptTarget target = _scriptTargets[i];
                if (!StoryScriptCatalog.IsSafeToTerminate(target.Name))
                {
                    continue;
                }

                if (EvoVNatives.GetNumberOfThreadsRunningScriptWithThisHash(target.Hash) > 0)
                {
                    EvoVNatives.TerminateAllScriptsWithThisName(target.Name);
                    if (_loggedTerminated.Add(target.Name))
                    {
                        _logger?.Debug(ModuleName, $"Terminated Story Mode script '{target.Name}'.");
                    }
                }
            }
        }

        private void HideStoryBlips()
        {
            PruneStaleHiddenBlips();

            Blip[] blips = World.GetAllBlips();
            if (blips == null || blips.Length == 0)
            {
                return;
            }

            for (int i = 0; i < blips.Length; i++)
            {
                Blip blip = blips[i];
                if (blip == null || !blip.Exists())
                {
                    continue;
                }

                int handle = blip.Handle;
                if (_isProtectedBlipHandle != null && _isProtectedBlipHandle(handle))
                {
                    continue;
                }

                int sprite = EvoVNatives.GetBlipSprite(handle);
                if (StoryScriptCatalog.IsProtectedBlipSprite(sprite))
                {
                    continue;
                }

                int currentDisplay = EvoVNatives.GetBlipInfoIdDisplay(handle);
                if (currentDisplay != 0)
                {
                    if (!_hiddenBlipDisplays.ContainsKey(handle))
                    {
                        _hiddenBlipDisplays[handle] = currentDisplay;
                    }

                    EvoVNatives.SetBlipDisplay(handle, 0);
                }
            }
        }

        private void PruneStaleHiddenBlips()
        {
            if (_hiddenBlipDisplays.Count == 0)
            {
                return;
            }

            List<int> staleHandles = null;
            foreach (int handle in _hiddenBlipDisplays.Keys)
            {
                if (!EvoVNatives.DoesBlipExist(handle))
                {
                    if (staleHandles == null)
                    {
                        staleHandles = new List<int>();
                    }

                    staleHandles.Add(handle);
                }
            }

            if (staleHandles != null)
            {
                for (int i = 0; i < staleHandles.Count; i++)
                {
                    _hiddenBlipDisplays.Remove(staleHandles[i]);
                }
            }
        }

        private void RestoreHiddenBlips()
        {
            foreach (KeyValuePair<int, int> entry in _hiddenBlipDisplays)
            {
                if (EvoVNatives.DoesBlipExist(entry.Key))
                {
                    EvoVNatives.SetBlipDisplay(entry.Key, entry.Value);
                }
            }

            _hiddenBlipDisplays.Clear();
        }

        private void ApplyWantedPolicy()
        {
            if (_config.EnableWanted && (_allowNaturalWanted == null || _allowNaturalWanted()))
            {
                EvoVNatives.SetMaxWantedLevel(5);
                return;
            }

            EvoVNatives.SetMaxWantedLevel(0);
            EvoVNatives.ClearPlayerWantedLevel();
        }

        private static void SuppressDeathArrestRestart()
        {
            EvoVNatives.PauseDeathArrestRestart(true);
            EvoVNatives.IgnoreNextRestart(true);
            EvoVNatives.SetFadeOutAfterDeath(false);
            EvoVNatives.SetFadeOutAfterArrest(false);
        }

        private static void RestoreDeathArrestRestart()
        {
            EvoVNatives.PauseDeathArrestRestart(false);
            EvoVNatives.IgnoreNextRestart(false);
            EvoVNatives.SetFadeOutAfterDeath(true);
            EvoVNatives.SetFadeOutAfterArrest(true);
        }
    }
}
