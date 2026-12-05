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
        private const int MaxBlipsPerSpriteSweep = 64;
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
        private readonly ScriptTarget[] _scriptTargets;
        private readonly Dictionary<int, int> _hiddenBlipDisplays = new Dictionary<int, int>();

        private bool _hasSwept;
        private long _lastSweepMs;

        public StoryIsolationModule(EvoVConfig config, EvoVLogger logger = null)
        {
            _config = config ?? throw new ArgumentNullException(nameof(config));
            _logger = logger;
            _scriptTargets = BuildScriptTargets();
        }

        public string Name => ModuleName;

        public int IntervalMs => 0;

        public void OnSandboxEnter()
        {
            _hasSwept = false;
            _lastSweepMs = 0;
            _hiddenBlipDisplays.Clear();

            SuppressDeathArrestRestart();
            EvoVNatives.ClearCodeRequestedAutosave();
            ApplyWantedPolicy();

            _logger?.Info(ModuleName, "Story Mode isolation activated.");
        }

        public void OnSandboxExit()
        {
            RestoreDeathArrestRestart();
            EvoVNatives.SetRandomEventFlag(true);
            EvoVNatives.SetMaxWantedLevel(5);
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
                RunPeriodicSweep();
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

        private void RunPeriodicSweep()
        {
            EvoVNatives.SetMissionFlag(false);
            EvoVNatives.SetRandomEventFlag(false);

            TerminateStoryScripts();
            HideStoryBlips();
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
                    _logger?.Debug(ModuleName, $"Terminated Story Mode script '{target.Name}'.");
                }
            }
        }

        private void HideStoryBlips()
        {
            IReadOnlyList<int> sprites = StoryScriptCatalog.SuppressedBlipSprites;
            for (int i = 0; i < sprites.Count; i++)
            {
                int sprite = sprites[i];
                if (StoryScriptCatalog.IsProtectedBlipSprite(sprite))
                {
                    continue;
                }

                int blip = EvoVNatives.GetFirstBlipInfoId(sprite);
                int iterations = 0;
                while (EvoVNatives.DoesBlipExist(blip) && iterations++ < MaxBlipsPerSpriteSweep)
                {
                    int actualSprite = EvoVNatives.GetBlipSprite(blip);
                    if (!StoryScriptCatalog.IsProtectedBlipSprite(actualSprite))
                    {
                        int currentDisplay = EvoVNatives.GetBlipInfoIdDisplay(blip);
                        if (currentDisplay != 0)
                        {
                            if (!_hiddenBlipDisplays.ContainsKey(blip))
                            {
                                _hiddenBlipDisplays[blip] = currentDisplay;
                            }

                            EvoVNatives.SetBlipDisplay(blip, 0);
                        }
                    }

                    blip = EvoVNatives.GetNextBlipInfoId(sprite);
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
            if (_config.EnableWanted)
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
