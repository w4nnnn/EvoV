using System;
using System.Collections.Generic;
using EvoV.Core;
using EvoV.Diagnostics;
using EvoV.GameBridge;
using EvoV.UI;
using GTA;
using LemonUI.Tools;

namespace EvoV.AI
{
    /// <summary>
    /// ox_target-style third-eye targeting module (pattern reference: CommunityOx/ox_target,
    /// MIT License; patterns only, no code copied). Holding Left Alt enters third-eye mode:
    /// firing/aim/melee controls are disabled, a camera raycast picks the targeted NPC and a
    /// filtered option list is offered. Mouse click executes the hovered option and closes
    /// the mode. The world is never frozen; the player can walk while the mode is active.
    /// </summary>
    public sealed class ThirdEyeTargetingModule : IEvoVModule
    {
        private const string ModuleName = "ThirdEye";

        // Control hashes verified against SHVDN3 Control enum (numeric values in comments):
        private const int ControlAim = 25;
        private const int ControlAttack = 26;
        private const int ControlMeleeAttackLight = 140;
        private const int ControlMeleeAttackHeavy = 141;
        private const int ControlMeleeAttackAlternate = 142;
        private const int ControlCursorAccept = 237;
        private const int ControlCursorX = 239;
        private const int ControlCursorY = 240;

        private static readonly int[] DisabledControls =
        {
            ControlAim,
            ControlAttack,
            ControlMeleeAttackLight,
            ControlMeleeAttackHeavy,
            ControlMeleeAttackAlternate
        };

        private readonly EvoVLogger _logger;
        private readonly NpcBrainModule _npcBrainModule;
        private readonly NpcCarryModule _npcCarryModule;
        private readonly Func<bool> _isSandboxActive;
        private readonly Func<bool> _isEnabled;
        private readonly ThirdEyeRaycaster _raycaster;
        private readonly EvoVUiCanvas _canvas = new EvoVUiCanvas();
        private string _cachedTargetingKeyRaw;
        private System.Windows.Forms.Keys _cachedTargetingKey = System.Windows.Forms.Keys.LMenu;

        private readonly ThirdEyeTargetSnapshot _emptySnapshot =
            new ThirdEyeTargetSnapshot(0, false, false, false, false, false, NpcBehaviorState.Idle, 0, 0f);

        private bool _isActive;
        private int _targetHandle;
        private long _targetLostSinceMs;
        private long _lastFrameMs;
        private long _reenterBlockUntilMs;
        private int _playerId;
        private bool _isCarryEnabled = true;

        /// <summary>
        /// Shared signal for other AI modules: true while the third-eye interaction UI is
        /// open. The proximity-view reaction gate uses it to suppress startle reactions and
        /// the notice prompt while the player is aiming the targeting cursor.
        /// </summary>
        public static bool IsInteractionUiOpen { get; private set; }

        /// <summary>
        /// Diagnostic snapshot of the most recent targeting decision; read-only telemetry.
        /// </summary>
        public int CurrentTargetHandle => _targetHandle;

        public bool IsActive => _isActive;

        public ThirdEyeTargetingModule(
            EvoVLogger logger,
            NpcBrainModule npcBrainModule,
            NpcCarryModule npcCarryModule,
            Func<bool> isSandboxActive,
            Func<bool> isEnabled = null)
        {
            _logger = logger;
            _npcBrainModule = npcBrainModule ?? throw new ArgumentNullException(nameof(npcBrainModule));
            _npcCarryModule = npcCarryModule ?? throw new ArgumentNullException(nameof(npcCarryModule));
            _isSandboxActive = isSandboxActive ?? throw new ArgumentNullException(nameof(isSandboxActive));
            _isEnabled = isEnabled;
            _raycaster = new ThirdEyeRaycaster(logger);
        }

        public string Name => ModuleName;

        public int IntervalMs => 0;

        public void OnSandboxEnter()
        {
            CloseMode(restoreControls: false);
        }

        public void OnSandboxExit()
        {
            CloseMode(restoreControls: true);
        }

        /// <summary>
        /// Closes the mode. Called from the sandbox lifecycle, the abort path and the normal
        /// close paths (key release, lost target, executed option).
        /// </summary>
        public void CloseMode(bool restoreControls)
        {
            if (!_isActive)
            {
                return;
            }

            _isActive = false;
            _targetHandle = 0;
            _targetLostSinceMs = 0;
            IsInteractionUiOpen = false;
            _raycaster.Reset();
            _canvas.ResetInputState();

            if (restoreControls)
            {
                RestoreControls();
            }

            _logger?.Debug(ModuleName, "Third-eye mode closed.");
        }

        public void Update(long nowMs)
        {
            try
            {
                _playerId = Game.Player.Handle;
                bool targetingKeyHeld = Game.IsKeyPressed(GetTargetingKey());
                bool enabled = _isEnabled == null || _isEnabled();
                bool sandboxActive = _isSandboxActive();

                if (_isActive)
                {
                    if (!targetingKeyHeld || !sandboxActive || !enabled)
                    {
                        CloseMode(restoreControls: true);
                        return;
                    }

                    TickActiveMode(nowMs);
                    return;
                }

                if (targetingKeyHeld && sandboxActive && enabled && nowMs >= _reenterBlockUntilMs)
                {
                    OpenMode(nowMs);
                }
            }
            catch (Exception ex)
            {
                _logger?.Error(ModuleName, "Third-eye update failed.", ex);
                CloseMode(restoreControls: true);
            }
            finally
            {
                _lastFrameMs = nowMs;
            }
        }

        private void OpenMode(long nowMs)
        {
            _isActive = true;
            _targetHandle = 0;
            _targetLostSinceMs = 0;
            IsInteractionUiOpen = true;
            _raycaster.Reset();
            _canvas.ResetInputState();
            DisableControls();
            _logger?.Debug(ModuleName, "Third-eye mode opened.");
        }

        private void DisableControls()
        {
            for (int i = 0; i < DisabledControls.Length; i++)
            {
                EvoVNatives.DisableControlAction(0, DisabledControls[i], true);
            }

            EvoVNatives.DisablePlayerFiring(_playerId, true);
        }

        private void RestoreControls()
        {
            for (int i = 0; i < DisabledControls.Length; i++)
            {
                EvoVNatives.EnableControlAction(0, DisabledControls[i], true);
            }

            EvoVNatives.DisablePlayerFiring(_playerId, false);
        }

        private void TickActiveMode(long nowMs)
        {
            // Controls must be disabled every frame: other scripts may re-enable them.
            DisableControls();

            EvoVConfig config = _npcBrainModule.Config;
            _isCarryEnabled = config == null || config.EnableBodyCarry;

            int hitHandle = _raycaster.Update(nowMs, ThirdEyeSpec.RaycastIntervalMs, Game.Player.Character.Handle);
            if (hitHandle != 0 && !ValidateTarget(hitHandle, nowMs))
            {
                hitHandle = 0;
            }

            if (hitHandle != 0)
            {
                _targetHandle = hitHandle;
                _targetLostSinceMs = 0;
            }
            else if (_targetHandle != 0)
            {
                if (_targetLostSinceMs == 0)
                {
                    _targetLostSinceMs = nowMs;
                }
                else if (nowMs - _targetLostSinceMs > ThirdEyeSpec.TargetLostGraceMs)
                {
                    CloseMode(restoreControls: true);
                    return;
                }
            }

            ThirdEyeTargetSnapshot target = _targetHandle != 0
                ? BuildSnapshot(_targetHandle, nowMs)
                : _emptySnapshot;

            DrawFrame(target, nowMs);
        }

        private bool ValidateTarget(int handle, long nowMs)
        {
            if (!_npcBrainModule.Registry.TryGetState(handle, out NpcTrackedState state) ||
                state.IsCop ||
                state.IsBeingCarried)
            {
                return false;
            }

            Ped ped = Entity.FromHandle(handle) as Ped;
            return ped != null && ped.Exists();
        }

        private ThirdEyeTargetSnapshot BuildSnapshot(int handle, long nowMs)
        {
            if (!_npcBrainModule.Registry.TryGetState(handle, out NpcTrackedState state))
            {
                return _emptySnapshot;
            }

            Ped ped = Entity.FromHandle(handle) as Ped;
            if (ped == null || !ped.Exists())
            {
                return _emptySnapshot;
            }

            Ped player = Game.Player?.Character;
            float distance = player != null && player.Exists()
                ? GTA.Math.Vector3.Distance(player.Position, ped.Position)
                : float.MaxValue;

            return new ThirdEyeTargetSnapshot(
                handle,
                state.IsCop,
                state.IsWounded,
                state.CurrentState == NpcBehaviorState.Surrendered,
                ped.IsDead,
                state.IsBeingCarried,
                state.CurrentState,
                state.RecentRobberyUntilMs,
                distance);
        }

        private void DrawFrame(ThirdEyeTargetSnapshot target, long nowMs)
        {
            _canvas.BeginFrame(waitAcceptRelease: false, out _);

            List<ThirdEyeOptionKind> options = ThirdEyeSpec.BuildOptions(
                target,
                nowMs,
                ClampCarryDistance(),
                _isCarryEnabled);

            float screenW = 1080f * Math.Max(1.0f, GameScreen.AspectRatio);
            bool hasTarget = target.Handle != 0;

            float dotSize = hasTarget ? ThirdEyeSpec.EyeDotSizeActive : ThirdEyeSpec.EyeDotSize;
            _canvas.DrawRect(
                screenW * 0.5f - dotSize * 0.5f,
                540f - dotSize * 0.5f,
                dotSize,
                dotSize,
                hasTarget ? EvoVUiTheme.AccentTeal : EvoVUiTheme.TextMuted);

            if (options.Count == 0)
            {
                return;
            }

            List<ThirdEyeOptionRow> rows = ThirdEyeSpec.LayoutRows(options, screenW);
            foreach (ThirdEyeOptionRow row in rows)
            {
                _canvas.DrawRect(
                    row.X,
                    row.Y,
                    row.Width,
                    row.Height,
                    _canvas.Hit(row.X, row.Y, row.Width, row.Height)
                        ? EvoVUiTheme.BgControlHover
                        : EvoVUiTheme.BgCard);
                _canvas.DrawText(
                    row.Label,
                    row.X + row.Width * 0.5f,
                    row.Y + (row.Height - 24f) * 0.5f - 2f,
                    0.3f,
                    EvoVUiTheme.TextPrimary,
                    GTA.UI.Alignment.Center,
                    GTA.UI.Font.ChaletLondon);
            }

            EvoVNatives.SetMouseCursorThisFrame();

            if (_canvas.LeftJustPressed)
            {
                int hitIndex = ThirdEyeSpec.HitTest(rows, _canvas.Cursor.X, _canvas.Cursor.Y);
                if (hitIndex >= 0)
                {
                    ExecuteOption(rows[hitIndex].Kind, target, nowMs);
                }
            }
        }

        private float ClampCarryDistance()
        {
            EvoVConfig config = _npcBrainModule.Config;
            float value = config != null ? config.CarryDistanceMeters : 1.8f;
            if (float.IsNaN(value) || float.IsInfinity(value) || value < 0.5f)
            {
                return 1.8f;
            }

            return value > 5f ? 5f : value;
        }

        /// <summary>
        /// Configured third-eye trigger key, re-parsed only when the raw config string
        /// changes; falls back to Left Alt when unset or invalid.
        /// </summary>
        private System.Windows.Forms.Keys GetTargetingKey()
        {
            string configured = _npcBrainModule.Config?.TargetingKey;
            if (!string.Equals(configured, _cachedTargetingKeyRaw, StringComparison.Ordinal))
            {
                _cachedTargetingKeyRaw = configured;
                _cachedTargetingKey = ParseTargetingKey(configured);
            }

            return _cachedTargetingKey;
        }

        private static System.Windows.Forms.Keys ParseTargetingKey(string rawKey)
        {
            if (!string.IsNullOrWhiteSpace(rawKey)
                && Enum.TryParse(rawKey.Trim(), ignoreCase: true, out System.Windows.Forms.Keys parsed)
                && parsed != System.Windows.Forms.Keys.None)
            {
                return parsed;
            }

            return System.Windows.Forms.Keys.LMenu;
        }

        private void ExecuteOption(ThirdEyeOptionKind kind, ThirdEyeTargetSnapshot target, long nowMs)
        {
            int handle = target.Handle;
            long gameTime = Game.GameTime;

            switch (kind)
            {
                case ThirdEyeOptionKind.Extort:
                    _npcBrainModule.ExtortPed(handle, gameTime);
                    break;
                case ThirdEyeOptionKind.Threaten:
                    _npcBrainModule.ThreatenPed(handle, gameTime);
                    break;
                case ThirdEyeOptionKind.Carry:
                    _npcCarryModule.CarryPed(handle);
                    break;
            }

            // The mode always closes on execution; a short block prevents a held Alt from
            // instantly reopening onto the same ped.
            CloseMode(restoreControls: true);
            _reenterBlockUntilMs = nowMs + ThirdEyeSpec.ReenterBlockMs;
        }
    }
}
