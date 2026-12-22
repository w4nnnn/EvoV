using System;
using System.Collections.Generic;
using EvoV.Core;
using EvoV.Diagnostics;
using EvoV.GameBridge;
using EvoV.Inventory;
using EvoV.UI;
using GTA;
using GTA.Math;
using LemonUI.Tools;
using Alignment = GTA.UI.Alignment;
using Font = GTA.UI.Font;

namespace EvoV.AI
{
    /// <summary>
    /// NPC looting module supporting both live surrendered civilians and dead/incapacitated
    /// bodies (including dead cops). Uses handle+modelHash validation to guard against
    /// recycled handles, reuses the same <c>_lootByHandle</c> record across surrender -> death
    /// to prevent double-looting, plays a kneel search animation with a ~2.8s progress bar
    /// styled in the Matcha Noir &amp; Hot Pink palette (DESIGN.md), and triggers witness crime
    /// detection if seen looting a body by NPCs or police.
    /// </summary>
    public sealed class NpcLootModule : IEvoVModule
    {
        private const string ModuleName = "NpcLoot";
        private const string SearchSurrenderedPrompt = "Press E to search";
        private const string SearchBodyPrompt = "Press E to search body";
        private const string KneelAnimDict = "amb@medic@standing@kneel@base";
        private const string KneelAnimClip = "base";
        private const int KneelAnimLoopFlag = 1;

        private const long LootUiGraceAfterCloseMs = 250;
        private const long CombatSuppressAfterCloseMs = 400;
        private const long SurrenderHoldWhileOpenMs = 1000;
        private const float UiAutoCloseSlackMeters = 2.0f;
        private const float DeadScanPaddingMeters = 0.7f;
        private const float MoveInputCancelThreshold = 0.15f;
        private const int AnimPlayingFlag = 3;

        // Common GTA V NPC weapon hashes checked in addition to catalog WeaponHashes.
        private static readonly uint[] ExtraNpcWeaponHashes =
        {
            0x5EF9FEC4U, // WEAPON_COMBATPISTOL (LSPD standard)
            0x99AEEB3BU, // WEAPON_PISTOL50
            0xD205520EU, // WEAPON_HEAVYPISTOL
            0xBFD21232U, // WEAPON_SNSPISTOL
            0x083839C4U, // WEAPON_VINTAGEPISTOL
            0xBFE256D4U, // WEAPON_PISTOL_MK2
            0x22D8FE39U, // WEAPON_APPISTOL
            0xBD248B55U, // WEAPON_MINISMG
            0xDB1AA450U, // WEAPON_MACHINEPISTOL
            0x0A3D4D34U, // WEAPON_COMBATPDW
            0xEFE7E2DFU, // WEAPON_ASSAULTSMG
            0xC0A3098DU, // WEAPON_SPECIALCARBINE
            0xAF113F99U, // WEAPON_ADVANCEDRIFLE
            0x7F229F94U, // WEAPON_BULLPUPRIFLE
            0x624FE830U, // WEAPON_COMPACTRIFLE
            0x7846A318U, // WEAPON_SAWNOFFSHOTGUN
            0xE284C527U, // WEAPON_ASSAULTSHOTGUN
            0x9D61E50FU, // WEAPON_BULLPUPSHOTGUN
            0x0C472FE2U, // WEAPON_HEAVYSNIPER
            0xC734385AU, // WEAPON_MARKSMANRIFLE
            0x678B81B1U  // WEAPON_NIGHTSTICK
        };

        private readonly NpcRegistry _registry;
        private readonly InventoryService _inventory;
        private readonly ItemDefCatalog _catalog;
        private readonly NpcBrainModule _brain;
        private readonly Func<bool> _isMenuOpen;
        private readonly Func<bool> _isCreatorOpen;
        private readonly Func<bool> _isCarrying;
        private readonly bool _deferSurrenderedPromptToInteraction;
        private readonly EvoVLogger _logger;

        private readonly Dictionary<int, NpcLootRecord> _lootByHandle = new Dictionary<int, NpcLootRecord>(32);
        private readonly List<int> _pruneBuffer = new List<int>(32);
        private readonly List<uint> _weaponHashBuffer = new List<uint>(8);
        private readonly Random _rng = new Random();
        private readonly BodySearchProgress _searchProgress = new BodySearchProgress();
        private readonly EvoVUiCanvas _progressCanvas = new EvoVUiCanvas();
        private readonly NpcLootUi _ui;

        private int _openHandle;
        private int _openModelHash;
        private bool _openIsDeadBody;
        private int _promptHandle;
        private string _activePromptText = string.Empty;
        private long _uiClosedAtMs;
        private long _combatSuppressUntilMs;
        private long _nowMs;
        private bool? _kneelDictExists;

        private readonly struct LootCandidate
        {
            public LootCandidate(int handle, int modelHash, bool isDeadBody, float distance)
            {
                Handle = handle;
                ModelHash = modelHash;
                IsDeadBody = isDeadBody;
                Distance = distance;
            }

            public int Handle { get; }
            public int ModelHash { get; }
            public bool IsDeadBody { get; }
            public float Distance { get; }
        }

        public NpcLootModule(
            NpcRegistry registry,
            InventoryService inventory,
            ItemDefCatalog catalog,
            NpcBrainModule brain,
            Func<bool> isMenuOpen = null,
            Func<bool> isCreatorOpen = null,
            Func<bool> isCarrying = null,
            EvoVLogger logger = null,
            bool deferSurrenderedPromptToInteraction = false)
        {
            _registry = registry ?? throw new ArgumentNullException(nameof(registry));
            _inventory = inventory ?? throw new ArgumentNullException(nameof(inventory));
            _catalog = catalog ?? throw new ArgumentNullException(nameof(catalog));
            _brain = brain;
            _isMenuOpen = isMenuOpen;
            _isCreatorOpen = isCreatorOpen;
            _isCarrying = isCarrying;
            _deferSurrenderedPromptToInteraction = deferSurrenderedPromptToInteraction;
            _logger = logger;

            _ui = new NpcLootUi(
                _inventory,
                _catalog,
                GetOpenLoot,
                IsBlocked,
                GetOpenNpcMoney,
                TransferNpcToPlayer,
                TransferPlayerToNpc,
                MoveNpcSlot,
                TakeAll,
                () => CloseUi(_nowMs),
                _logger);
        }

        public string Name => ModuleName;

        public int IntervalMs => 0;

        public bool IsOpen => _openHandle != 0;

        public bool IsSearching => _searchProgress.IsActive;

        /// <summary>
        /// Starts a live surrender frisk directly from the NPC conversation menu.
        /// Returns false if the target is not a valid live surrendered ped or its loot is already exhausted.
        /// </summary>
        public bool TryBeginSearchPed(Ped playerPed, Ped targetPed, long nowMs)
        {
            if (IsOpen || IsSearching || IsBlocked() ||
                (_inventory != null && _inventory.IsOpen) ||
                (_isCarrying != null && _isCarrying()))
            {
                return false;
            }

            if (playerPed == null || !playerPed.Exists() || playerPed.IsDead || playerPed.IsInVehicle() ||
                targetPed == null || !targetPed.Exists() || targetPed.IsDead || targetPed.IsInjured ||
                IsPedCarried(targetPed.Handle))
            {
                return false;
            }

            if (!_registry.TryGetState(targetPed.Handle, out NpcTrackedState state) ||
                state.CurrentState != NpcBehaviorState.Surrendered ||
                state.IsDeadOrInjured)
            {
                return false;
            }

            int modelHash = targetPed.Model.Hash;
            if (IsRecordExhausted(targetPed.Handle, modelHash))
            {
                return false;
            }

            float dist = EvoVMath.Distance(
                playerPed.Position.X, playerPed.Position.Y, playerPed.Position.Z,
                targetPed.Position.X, targetPed.Position.Y, targetPed.Position.Z);

            EnsureKneelAnimDictRequested();
            var candidate = new LootCandidate(targetPed.Handle, modelHash, isDeadBody: false, dist);
            BeginSearch(playerPed, candidate, nowMs);
            return IsSearching;
        }

        /// <summary>
        /// Ensures loot is materialized for the ped (reusing any existing loot record, including
        /// after frisking) and returns whether the ped still carries a <c>phone</c> item.
        /// </summary>
        public bool EnsurePedLootAndCheckHasPhone(Ped ped)
        {
            if (ped == null || !ped.Exists())
            {
                return false;
            }

            NpcLootRecord record = EnsureLootRecord(ped, isDeadBody: ped.IsDead || ped.IsInjured);
            if (record == null)
            {
                return true;
            }

            SyncLivePedPhoneState(record);
            return _registry.TryGetState(ped.Handle, out NpcTrackedState state) ? state.HasPhone : HasPhoneItem(record.Items);
        }

        private void SyncLivePedPhoneState(NpcLootRecord record)
        {
            if (record == null || !_registry.TryGetState(record.Handle, out NpcTrackedState state))
            {
                return;
            }

            state.HasPhone = HasPhoneItem(record.Items);
        }

        private static bool HasPhoneItem(List<InventoryItem> items)
        {
            if (items == null)
            {
                return false;
            }

            for (int i = 0; i < items.Count; i++)
            {
                InventoryItem item = items[i];
                if (item != null && item.Amount > 0 &&
                    string.Equals(item.DefName, "phone", StringComparison.OrdinalIgnoreCase))
                {
                    return true;
                }
            }

            return false;
        }

        /// <summary>
        /// Esc keybind path: cancels an active body search or closes the loot window if open.
        /// Runs the same close bookkeeping as in-UI Esc handling so a held Esc cannot reopen
        /// the pause menu.
        /// </summary>
        public void CloseFromKeybind()
        {
            if (IsSearching)
            {
                CancelBodySearch(Game.Player?.Character);
                EvoVNatives.DisableControlAction(0, (int)Control.FrontendPauseAlternate, true);
                return;
            }

            if (!IsOpen)
            {
                return;
            }

            CloseUi(_nowMs);
            EvoVNatives.DisableControlAction(0, (int)Control.FrontendPauseAlternate, true);
        }

        public void OnSandboxEnter()
        {
            _lootByHandle.Clear();
            _searchProgress.Cancel();
            _openHandle = 0;
            _openModelHash = 0;
            _openIsDeadBody = false;
            _promptHandle = 0;
            _activePromptText = string.Empty;
            _uiClosedAtMs = 0;
            _combatSuppressUntilMs = 0;
            _kneelDictExists = null;
        }

        public void OnSandboxExit()
        {
            Ped playerPed = Game.Player?.Character;
            CancelBodySearch(playerPed);
            StopKneelAnimation(playerPed);
            _lootByHandle.Clear();
            _openHandle = 0;
            _openModelHash = 0;
            _openIsDeadBody = false;
            _promptHandle = 0;
            _activePromptText = string.Empty;
            _combatSuppressUntilMs = 0;
        }

        public void Update(long nowMs)
        {
            _nowMs = nowMs;

            if (IsOpen)
            {
                if (!_openIsDeadBody)
                {
                    HoldSurrenderedNpc(_openHandle, nowMs);
                }

                MaintainKneelAnimation(Game.Player?.Character);
                _ui.UpdateAndDraw(nowMs);
                if (IsOpen && !IsOpenStillValid())
                {
                    CloseUi(nowMs);
                }

                return;
            }

            if (IsSearching)
            {
                UpdateBodySearch(nowMs);
                return;
            }

            // Grace window after the window closes: keep the combat mouse controls disabled so
            // the same held click that chose / closed cannot fall through to the weapon.
            if (SuppressCombatDuringGrace(nowMs))
            {
                ClearPrompt();
                return;
            }

            if (IsBlocked() || (_inventory != null && _inventory.IsOpen) || (_isCarrying != null && _isCarrying()))
            {
                ClearPrompt();
                return;
            }

            Ped playerPed = Game.Player?.Character;
            if (playerPed == null || !playerPed.Exists() || playerPed.IsDead || Game.Player.IsDead || playerPed.IsInVehicle())
            {
                ClearPrompt();
                PruneLoot();
                return;
            }

            if (FindBestCandidate(playerPed, playerPed.Position, nowMs, out LootCandidate candidate))
            {
                EnsureKneelAnimDictRequested();
                SetPrompt(candidate.IsDeadBody ? SearchBodyPrompt : SearchSurrenderedPrompt);
                EvoVNatives.DisableControlAction(0, (int)Control.Context, true);
                if (nowMs - _uiClosedAtMs >= LootUiGraceAfterCloseMs &&
                    EvoVNatives.IsDisabledControlJustPressed(0, (int)Control.Context))
                {
                    BeginSearch(playerPed, candidate, nowMs);
                }
            }
            else
            {
                ClearPrompt();
            }
        }

        private void BeginSearch(Ped playerPed, LootCandidate candidate, long nowMs)
        {
            Ped targetPed = Entity.FromHandle(candidate.Handle) as Ped;
            if (targetPed == null || !targetPed.Exists() ||
                !NpcLootEvaluator.MatchesLootTarget(true, candidate.ModelHash, targetPed.Model.Hash))
            {
                return;
            }

            if (!candidate.IsDeadBody && !_registry.TryGetState(candidate.Handle, out _))
            {
                return;
            }

            NpcLootRecord record = EnsureLootRecord(targetPed, candidate.IsDeadBody);
            if (record == null || record.IsExhausted)
            {
                return;
            }

            if (!candidate.IsDeadBody)
            {
                HoldSurrenderedNpc(candidate.Handle, nowMs);
            }

            Vector3 pos = playerPed.Position;
            _searchProgress.Begin(
                candidate.Handle,
                candidate.ModelHash,
                pos.X,
                pos.Y,
                pos.Z,
                playerPed.Health,
                nowMs,
                BodySearchProgress.ResolveDurationMs(candidate.IsDeadBody),
                isDeadBody: candidate.IsDeadBody);

            ClearPrompt();

            if (NpcLootEvaluator.ShouldTriggerBodyLootWitness(
                    isDeadBody: candidate.IsDeadBody,
                    alreadyReportedForBody: record.WitnessReported,
                    isStartingSearch: true))
            {
                record.WitnessReported = true;
                _brain?.ReportBodyLootCrime(nowMs, targetPed.Position, targetPed.Handle);
            }

            StartKneelAnimation(playerPed);
            _logger?.Debug(ModuleName, $"Started {(candidate.IsDeadBody ? "body" : "surrender")} search for ped {candidate.Handle} (role={record.Role}).");
        }

        private void UpdateBodySearch(long nowMs)
        {
            ClearPrompt();

            int targetHandle = _searchProgress.TargetHandle;
            int targetModelHash = _searchProgress.TargetModelHash;
            bool isDeadBody = _searchProgress.IsDeadBody;

            if (!isDeadBody)
            {
                HoldSurrenderedNpc(targetHandle, nowMs);
            }

            Ped playerPed = Game.Player?.Character;
            bool playerExists = playerPed != null && playerPed.Exists();
            bool playerDeadOrRagdoll = !playerExists || playerPed.IsDead || Game.Player.IsDead || playerPed.IsRagdoll;
            bool playerInVehicle = playerExists && playerPed.IsInVehicle();
            Vector3 playerPos = playerExists ? playerPed.Position : Vector3.Zero;
            int playerHealth = playerExists ? playerPed.Health : 0;

            bool blocked = IsBlocked() ||
                           (_inventory != null && _inventory.IsOpen) ||
                           (_isCarrying != null && _isCarrying());

            Ped targetPed = Entity.FromHandle(targetHandle) as Ped;
            bool targetValid = targetPed != null &&
                               targetPed.Exists() &&
                               NpcLootEvaluator.MatchesLootTarget(true, targetModelHash, targetPed.Model.Hash) &&
                               !IsPedCarried(targetHandle);

            if (targetValid)
            {
                if (isDeadBody)
                {
                    targetValid = targetPed.IsDead || targetPed.IsInjured;
                }
                else
                {
                    targetValid = !targetPed.IsDead &&
                                  !targetPed.IsInjured &&
                                  _registry.TryGetState(targetHandle, out NpcTrackedState state) &&
                                  state.CurrentState == NpcBehaviorState.Surrendered;
                }
            }

            bool movingInput =
                Math.Abs(EvoVNatives.GetDisabledControlNormal(0, (int)Control.MoveUpDown)) > MoveInputCancelThreshold ||
                Math.Abs(EvoVNatives.GetDisabledControlNormal(0, (int)Control.MoveLeftRight)) > MoveInputCancelThreshold ||
                EvoVNatives.IsDisabledControlPressed(0, (int)Control.Jump) ||
                EvoVNatives.IsDisabledControlPressed(0, (int)Control.Sprint);

            bool attacking =
                EvoVNatives.IsDisabledControlPressed(0, (int)Control.Attack) ||
                EvoVNatives.IsDisabledControlPressed(0, (int)Control.Attack2) ||
                EvoVNatives.IsDisabledControlPressed(0, (int)Control.Aim) ||
                EvoVNatives.IsDisabledControlPressed(0, (int)Control.MeleeAttackLight) ||
                EvoVNatives.IsDisabledControlPressed(0, (int)Control.MeleeAttackHeavy) ||
                (playerExists && (EvoVNatives.IsPedShooting(playerPed.Handle) || playerPed.IsPerformingMeleeAction));

            BodySearchTickResult result = _searchProgress.Tick(
                nowMs,
                targetValid,
                playerPos.X,
                playerPos.Y,
                playerPos.Z,
                playerHealth,
                movingInput,
                attacking,
                playerInVehicle,
                playerDeadOrRagdoll,
                blocked);

            if (result == BodySearchTickResult.Cancelled)
            {
                StopKneelAnimation(playerPed);
                _logger?.Debug(ModuleName, $"Search cancelled for ped {targetHandle}.");
                return;
            }

            if (result == BodySearchTickResult.Completed)
            {
                _searchProgress.Cancel();
                OpenUi(targetHandle, targetModelHash, isDeadBody, nowMs);
                if (!IsOpen)
                {
                    StopKneelAnimation(playerPed);
                }

                return;
            }

            if (result == BodySearchTickResult.InProgress)
            {
                MaintainKneelAnimation(playerPed);
                DrawSearchProgressBar(_searchProgress.Progress, isDeadBody);
            }
        }

        private void CancelBodySearch(Ped playerPed)
        {
            if (!_searchProgress.IsActive)
            {
                return;
            }

            _searchProgress.Cancel();
            StopKneelAnimation(playerPed);
        }

        private void EnsureKneelAnimDictRequested()
        {
            if (!_kneelDictExists.HasValue)
            {
                _kneelDictExists = EvoVNatives.DoesAnimDictExist(KneelAnimDict);
            }

            if (_kneelDictExists.Value && !EvoVNatives.HasAnimDictLoaded(KneelAnimDict))
            {
                EvoVNatives.RequestAnimDict(KneelAnimDict);
            }
        }

        private void StartKneelAnimation(Ped playerPed)
        {
            if (playerPed == null || !playerPed.Exists())
            {
                return;
            }

            EnsureKneelAnimDictRequested();
            if (_kneelDictExists != true)
            {
                return;
            }

            if (EvoVNatives.HasAnimDictLoaded(KneelAnimDict))
            {
                EvoVNatives.TaskPlayAnim(
                    playerPed.Handle,
                    KneelAnimDict,
                    KneelAnimClip,
                    8.0f,
                    -4.0f,
                    -1,
                    KneelAnimLoopFlag);
            }
        }

        private void MaintainKneelAnimation(Ped playerPed)
        {
            if (playerPed == null || !playerPed.Exists())
            {
                return;
            }

            EnsureKneelAnimDictRequested();
            if (_kneelDictExists != true || !EvoVNatives.HasAnimDictLoaded(KneelAnimDict))
            {
                return;
            }

            if (!EvoVNatives.IsEntityPlayingAnim(playerPed.Handle, KneelAnimDict, KneelAnimClip, AnimPlayingFlag))
            {
                EvoVNatives.TaskPlayAnim(
                    playerPed.Handle,
                    KneelAnimDict,
                    KneelAnimClip,
                    8.0f,
                    -4.0f,
                    -1,
                    KneelAnimLoopFlag);
            }
        }

        private static void StopKneelAnimation(Ped playerPed)
        {
            if (playerPed == null || !playerPed.Exists())
            {
                return;
            }

            if (EvoVNatives.IsEntityPlayingAnim(playerPed.Handle, KneelAnimDict, KneelAnimClip, AnimPlayingFlag))
            {
                EvoVNatives.StopAnimTask(playerPed.Handle, KneelAnimDict, KneelAnimClip, -4.0f);
                EvoVNatives.ClearPedTasks(playerPed.Handle);
            }
        }

        private void DrawSearchProgressBar(float progress, bool isDeadBody)
        {
            float clamped = Math.Max(0f, Math.Min(1f, progress));
            float screenW = 1080f * Math.Max(1.0f, GameScreen.AspectRatio);
            const float barW = 300f;
            const float barH = 10f;
            const float padX = 20f;
            const float padTop = 14f;
            const float textToBarGap = 32f;
            const float padBottom = 16f;
            const float panelW = barW + padX * 2f;
            const float panelH = padTop + textToBarGap + barH + padBottom;
            float panelX = (screenW - panelW) * 0.5f;
            float panelY = 876f;
            float barX = panelX + padX;
            float barY = panelY + padTop + textToBarGap;

            _progressCanvas.DrawRect(panelX, panelY, panelW, panelH, InventoryPalette.Bg);
            _progressCanvas.DrawOutline(panelX, panelY, panelW, panelH, 1f, InventoryPalette.OutlineVariant);
            _progressCanvas.DrawText(
                isDeadBody ? "Searching body..." : "Searching...",
                screenW * 0.5f,
                panelY + padTop,
                0.28f,
                InventoryPalette.Text,
                Alignment.Center,
                Font.ChaletLondon);

            _progressCanvas.DrawRect(barX, barY, barW, barH, InventoryPalette.BgSolid);
            _progressCanvas.DrawOutline(barX, barY, barW, barH, 1f, InventoryPalette.OutlineVariant);
            if (clamped > 0.001f)
            {
                _progressCanvas.DrawRect(barX, barY, barW * clamped, barH, InventoryPalette.Accent);
            }
        }

        private bool FindBestCandidate(Ped playerPed, Vector3 playerPos, long nowMs, out LootCandidate best)
        {
            float bestDist = float.MaxValue;
            best = default;

            // 1. Live surrendered NPCs from NpcRegistry (with pre-generation in radius).
            foreach (KeyValuePair<int, NpcTrackedState> pair in _registry.States)
            {
                NpcTrackedState state = pair.Value;
                if (state == null || state.IsDeadOrInjured)
                {
                    continue;
                }

                float dist = EvoVMath.Distance(playerPos.X, playerPos.Y, playerPos.Z, state.X, state.Y, state.Z);

                if (NpcLootEvaluator.ShouldPreGenerateLoot(state, dist, nowMs) && !_lootByHandle.ContainsKey(pair.Key))
                {
                    Ped prePed = Entity.FromHandle(pair.Key) as Ped;
                    if (prePed != null && prePed.Exists())
                    {
                        EnsureLootRecord(prePed, isDeadBody: false);
                    }
                }

                if (_deferSurrenderedPromptToInteraction)
                {
                    continue;
                }

                if (!NpcLootEvaluator.IsLootCandidate(state, dist, nowMs))
                {
                    continue;
                }

                if (dist < bestDist)
                {
                    Ped target = Entity.FromHandle(pair.Key) as Ped;
                    if (target == null || !target.Exists() || IsPedCarried(pair.Key))
                    {
                        continue;
                    }

                    if (!EvoVNatives.HasEntityClearLosToEntityInFront(playerPed.Handle, pair.Key))
                    {
                        continue;
                    }

                    int modelHash = target.Model.Hash;
                    if (IsRecordExhausted(pair.Key, modelHash))
                    {
                        continue;
                    }

                    bestDist = dist;
                    best = new LootCandidate(pair.Key, modelHash, isDeadBody: false, dist);
                }
            }

            // 2. Nearby dead/incapacitated bodies (scanned directly from world, not limited to NpcRegistry).
            Ped[] nearby = World.GetNearbyPeds(playerPed, NpcLootEvaluator.DeadBodyInteractRangeMeters + DeadScanPaddingMeters);
            if (nearby != null)
            {
                for (int i = 0; i < nearby.Length; i++)
                {
                    Ped candidate = nearby[i];
                    if (candidate == null || !candidate.Exists() || candidate.IsPlayer || !candidate.IsHuman)
                    {
                        continue;
                    }

                    bool isDeadOrInjured = candidate.IsDead || candidate.IsInjured;
                    if (!isDeadOrInjured)
                    {
                        continue;
                    }

                    int handle = candidate.Handle;
                    int modelHash = candidate.Model.Hash;
                    bool isCarried = IsPedCarried(handle);
                    bool isExhausted = IsRecordExhausted(handle, modelHash);
                    Vector3 cPos = candidate.Position;
                    float dist = EvoVMath.Distance(playerPos.X, playerPos.Y, playerPos.Z, cPos.X, cPos.Y, cPos.Z);

                    if (!NpcLootEvaluator.IsDeadBodyLootCandidate(
                            pedExists: true,
                            isDeadOrInjured: true,
                            isBeingCarried: isCarried,
                            isInVehicle: candidate.IsInVehicle(),
                            isExhausted: isExhausted,
                            distanceMeters: dist))
                    {
                        continue;
                    }

                    if (dist >= bestDist)
                    {
                        continue;
                    }

                    if (dist > 1.25f && !EvoVNatives.HasEntityClearLosToEntityAdjustForCover(playerPed.Handle, handle))
                    {
                        continue;
                    }

                    bestDist = dist;
                    best = new LootCandidate(handle, modelHash, isDeadBody: true, dist);
                }
            }

            return best.Handle != 0;
        }

        private bool IsPedCarried(int handle)
        {
            if (handle == 0)
            {
                return false;
            }

            if (_registry.IsBeingCarried(handle))
            {
                return true;
            }

            return EvoVNatives.IsEntityAttached(handle);
        }

        private bool IsRecordExhausted(int handle, int currentModelHash)
        {
            if (_lootByHandle.TryGetValue(handle, out NpcLootRecord record) &&
                NpcLootEvaluator.MatchesLootTarget(true, record.ModelHash, currentModelHash))
            {
                return record.IsExhausted;
            }

            return false;
        }

        private NpcLootRecord EnsureLootRecord(Ped ped, bool isDeadBody)
        {
            if (ped == null || !ped.Exists())
            {
                return null;
            }

            int handle = ped.Handle;
            int modelHash = ped.Model.Hash;
            _lootByHandle.TryGetValue(handle, out NpcLootRecord existing);

            bool isCop = false;
            bool isGang = false;
            NpcSocioTier socioTier = NpcSocioTier.Mid;
            int existingMoney = EvoVNatives.GetPedMoney(handle);
            bool cashAlreadyExtracted = false;

            if (_registry.TryGetState(handle, out NpcTrackedState state))
            {
                isCop = state.IsCop;
                isGang = state.IsGangOrSecurity;
                socioTier = state.SocioTier;
                existingMoney = Math.Max(state.PedMoney, existingMoney);
                cashAlreadyExtracted = state.CashDroppedForExtortion;
            }
            else if (_brain != null)
            {
                _brain.ClassifyPedRole(handle, out isCop, out isGang);
                socioTier = NpcProfileClassifier.ClassifySocioTier(
                    EvoVNatives.GetNameOfZone(ped.Position.X, ped.Position.Y, ped.Position.Z),
                    EvoVNatives.GetPedType(handle),
                    existingMoney,
                    isGang);
            }

            NpcLootRole role = NpcLootEvaluator.ClassifyRole(isCop, isGang);
            IReadOnlyList<ItemDef> defs = _catalog.GetAll();
            IReadOnlyList<uint> carriedWeapons = CollectPedWeapons(ped, defs);

            bool reused = existing != null && NpcLootEvaluator.MatchesLootTarget(true, existing.ModelHash, modelHash);

            NpcLootRecord record = NpcLootEvaluator.ResolveOrReuseLootRecord(
                existing,
                handle,
                modelHash,
                isDeadBody,
                role,
                socioTier,
                defs,
                carriedWeapons,
                existingMoney,
                cashAlreadyExtracted,
                _rng,
                hash => TryGetMaxClipForWeapon(ped, hash));

            _lootByHandle[handle] = record;
            SyncLivePedPhoneState(record);

            // Zero native ped money & extortion flag once materialized so cash is never duplicated.
            if (!reused && !cashAlreadyExtracted)
            {
                if (state != null)
                {
                    state.PedMoney = 0;
                    state.PendingExtortionDropAmount = 0;
                    state.CashDroppedForExtortion = true;
                }

                EvoVNatives.SetPedMoney(handle, 0);
            }

            if (!reused)
            {
                _logger?.Debug(ModuleName, $"Rolled {(isDeadBody ? "body" : "surrender")} loot for ped {handle} (role={role}, items={record.Items.Count}).");
            }

            return record;
        }

        private IReadOnlyList<uint> CollectPedWeapons(Ped ped, IReadOnlyList<ItemDef> defs)
        {
            _weaponHashBuffer.Clear();
            if (ped == null || !ped.Exists() || ped.Weapons == null)
            {
                return _weaponHashBuffer;
            }

            try
            {
                Weapon current = ped.Weapons.Current;
                if (current != null && current.Hash != WeaponHash.Unarmed)
                {
                    AddUniqueWeaponHash(unchecked((uint)current.Hash));
                }

                Weapon best = ped.Weapons.BestWeapon;
                if (best != null && best.Hash != WeaponHash.Unarmed)
                {
                    AddUniqueWeaponHash(unchecked((uint)best.Hash));
                }

                if (defs != null)
                {
                    for (int i = 0; i < defs.Count; i++)
                    {
                        ItemDef def = defs[i];
                        if (def == null || !def.IsWeaponType || def.WeaponHash == 0)
                        {
                            continue;
                        }

                        var wh = (WeaponHash)def.WeaponHash;
                        if (ped.Weapons.HasWeapon(wh))
                        {
                            AddUniqueWeaponHash(def.WeaponHash);
                        }
                    }
                }

                for (int i = 0; i < ExtraNpcWeaponHashes.Length; i++)
                {
                    uint extraHash = ExtraNpcWeaponHashes[i];
                    if (ped.Weapons.HasWeapon((WeaponHash)extraHash))
                    {
                        AddUniqueWeaponHash(extraHash);
                    }
                }
            }
            catch (Exception ex)
            {
                _logger?.Warn(ModuleName, $"Failed to inspect weapons on ped {ped.Handle}: {ex.Message}");
            }

            return _weaponHashBuffer;
        }

        private void AddUniqueWeaponHash(uint hash)
        {
            if (hash == 0 || hash == WeaponAmmoSync.UnarmedWeaponHash)
            {
                return;
            }

            for (int i = 0; i < _weaponHashBuffer.Count; i++)
            {
                if (_weaponHashBuffer[i] == hash)
                {
                    return;
                }
            }

            _weaponHashBuffer.Add(hash);
        }

        private static int TryGetMaxClipForWeapon(Ped ped, uint weaponHash)
        {
            if (ped == null || !ped.Exists() || ped.Weapons == null || weaponHash == 0)
            {
                return 0;
            }

            try
            {
                Weapon wep = ped.Weapons[(WeaponHash)weaponHash];
                if (wep != null && wep.IsPresent && wep.MaxAmmoInClip > 0)
                {
                    return wep.MaxAmmoInClip;
                }
            }
            catch
            {
                // Ignore native weapon query failures; evaluator uses realistic defaults.
            }

            return 0;
        }

        private IReadOnlyList<InventoryItem> GetOpenLoot()
        {
            if (_openHandle != 0 &&
                _lootByHandle.TryGetValue(_openHandle, out NpcLootRecord record) &&
                record.Items != null)
            {
                return record.Items;
            }

            return Array.Empty<InventoryItem>();
        }

        /// <summary>
        /// NPC cash for the header money box, summed live from the open NPC's loot bag; -1 hides the box.
        /// </summary>
        private int GetOpenNpcMoney()
        {
            if (_openHandle != 0 &&
                _lootByHandle.TryGetValue(_openHandle, out NpcLootRecord record) &&
                record.Items != null)
            {
                return NpcLootEvaluator.GetTotalAmount(record.Items, ItemDef.NameCash);
            }

            return -1;
        }

        private void OpenUi(int handle, int expectedModelHash, bool isDeadBody, long nowMs)
        {
            if (handle == 0)
            {
                return;
            }

            Ped targetPed = Entity.FromHandle(handle) as Ped;
            if (targetPed == null || !targetPed.Exists() ||
                !NpcLootEvaluator.MatchesLootTarget(true, expectedModelHash, targetPed.Model.Hash))
            {
                return;
            }

            NpcTrackedState state = null;
            if (!isDeadBody && !_registry.TryGetState(handle, out state))
            {
                return;
            }

            NpcLootRecord record = EnsureLootRecord(targetPed, isDeadBody);
            if (record == null)
            {
                return;
            }

            record.HasBeenSearched = true;
            _openHandle = handle;
            _openModelHash = expectedModelHash;
            _openIsDeadBody = isDeadBody;
            _ui.ResetInputState();
            _ui.SetTitle(BuildTitle(targetPed, isDeadBody, record.Role));

            if (!isDeadBody && state != null)
            {
                // Latch the robbery window so the brain/carry modules do not re-roll this NPC.
                state.RecentRobberyUntilMs = Math.Max(state.RecentRobberyUntilMs, nowMs + NpcLootEvaluator.LootRobberyLatchMs);

                // Pin the surrender while the window is open. The aim-threat refresh cannot run
                // here because Aim is disabled by the UI, so without this the 8000ms surrender /
                // 9000ms extortion windows expire mid-loot and force the window to auto-close.
                long holdUntil = nowMs + SurrenderHoldWhileOpenMs;
                state.SurrenderLockedUntilMs = Math.Max(state.SurrenderLockedUntilMs, holdUntil);
                state.StateExpiresAtMs = Math.Max(state.StateExpiresAtMs, holdUntil);
            }

            ClearPrompt();
            _logger?.Debug(ModuleName, $"Loot window opened for {(isDeadBody ? "body" : "ped")} {handle}.");
        }

        /// <summary>
        /// Keeps the target NPC surrendered while the player is searching (both during the
        /// progress bar and while the loot window is open), refreshing the lock so neither
        /// the surrender nor the extortion expiry can pull it out of the pose.
        /// </summary>
        private void HoldSurrenderedNpc(int handle, long nowMs)
        {
            if (handle == 0 || !_registry.TryGetState(handle, out NpcTrackedState state))
            {
                return;
            }

            long holdUntil = nowMs + SurrenderHoldWhileOpenMs;
            state.SurrenderLockedUntilMs = Math.Max(state.SurrenderLockedUntilMs, holdUntil);
            state.StateExpiresAtMs = Math.Max(state.StateExpiresAtMs, holdUntil);
            state.BeingSearchedUntilMs = Math.Max(state.BeingSearchedUntilMs, holdUntil);
        }

        private bool SuppressCombatDuringGrace(long nowMs) =>
            EvoVUiCanvas.SuppressCombatDuringGrace(ref _combatSuppressUntilMs, nowMs);

        private static string BuildTitle(Ped ped, bool isDeadBody, NpcLootRole role)
        {
            if (isDeadBody)
            {
                switch (role)
                {
                    case NpcLootRole.Police:
                        return "SEARCHING BODY (POLICE)";
                    case NpcLootRole.GangCriminal:
                        return "SEARCHING BODY (GANG)";
                    default:
                        return "SEARCHING BODY";
                }
            }

            string label = ped != null && ped.Exists() ? ped.Model.ToString() : "NPC";
            return $"SEARCHING: {label}";
        }

        private void CloseUi(long nowMs)
        {
            if (_openHandle == 0)
            {
                return;
            }

            _openHandle = 0;
            _openModelHash = 0;
            _openIsDeadBody = false;
            _uiClosedAtMs = nowMs;
            _combatSuppressUntilMs = nowMs + CombatSuppressAfterCloseMs;
            _ui.ResetInputState();
            StopKneelAnimation(Game.Player?.Character);
            PruneLoot();
            _logger?.Debug(ModuleName, "Loot window closed.");
        }

        private ItemDef ResolveDef(string name)
        {
            return _catalog.TryGet(name, out ItemDef def) ? def : null;
        }

        private bool TransferNpcToPlayer(int npcSlot, int targetPlayerSlot)
        {
            if (_openHandle == 0 || !_lootByHandle.TryGetValue(_openHandle, out NpcLootRecord record))
            {
                return false;
            }

            List<InventoryItem> loot = record.Items;
            InventoryItem npcEntry = NpcLootEvaluator.GetLootAtSlot(loot, npcSlot);
            if (npcEntry == null || !_catalog.TryGet(npcEntry.DefName, out ItemDef npcDef))
            {
                return false;
            }

            // If targetPlayerSlot is occupied by a different item, this will swap -> snapshot weapon ammo first.
            InventoryItem existingPlayer = targetPlayerSlot >= 0 ? _inventory.Inventory.GetSlot(targetPlayerSlot) : null;
            ItemDef existingPlayerDef = existingPlayer != null ? ResolveDef(existingPlayer.DefName) : null;
            if (existingPlayer != null && existingPlayerDef != null)
            {
                _inventory.SnapshotLiveWeaponAmmo(existingPlayer, existingPlayerDef);
            }

            int amount = npcEntry.Amount;
            if (NpcLootEvaluator.TryTransferNpcSlotToPlayer(
                _inventory.Inventory,
                loot,
                npcSlot,
                targetPlayerSlot,
                ResolveDef,
                out bool swapped))
            {
                bool cashMoved = npcDef.IsCashItem || (existingPlayerDef != null && existingPlayerDef.IsCashItem);
                if (swapped && existingPlayer != null && existingPlayerDef != null)
                {
                    _inventory.CompleteExternalRemoval(existingPlayer, existingPlayerDef);
                }
                else
                {
                    if (cashMoved)
                    {
                        _inventory.SyncCashMirror();
                    }

                    _inventory.SaveNow("loot-transfer-in");
                }

                if (cashMoved && swapped)
                {
                    _inventory.SyncCashMirror();
                }

                if (npcDef.IsWeaponType)
                {
                    SyncLivePedDisarmState(record, npcDef);
                }

                SyncLivePedPhoneState(record);

                string takenText = npcDef.IsMoneyItem ? InventoryPalette.Cash(amount) : $"{amount}x {npcDef.Label}";
                _ui.Notify(swapped ? $"Ditukar: {npcDef.Label}" : $"Diambil: {takenText}", _nowMs);
                return true;
            }

            _ui.Notify("Tas penuh / berat melebihi batas", _nowMs);
            return false;
        }

        private bool TransferPlayerToNpc(int playerSlot, int targetNpcSlot)
        {
            if (_openHandle == 0 || !_lootByHandle.TryGetValue(_openHandle, out NpcLootRecord record))
            {
                return false;
            }

            List<InventoryItem> loot = record.Items;
            InventoryItem playerItem = _inventory.Inventory.GetSlot(playerSlot);
            if (playerItem == null || !_catalog.TryGet(playerItem.DefName, out ItemDef playerDef))
            {
                return false;
            }

            _inventory.SnapshotLiveWeaponAmmo(playerItem, playerDef);
            InventoryItem snapshot = new InventoryItem
            {
                DefName = playerItem.DefName,
                Amount = playerItem.Amount,
                Serial = playerItem.Serial,
                Ammo = playerItem.Ammo
            };

            if (NpcLootEvaluator.TryTransferPlayerSlotToNpc(
                _inventory.Inventory,
                loot,
                playerSlot,
                targetNpcSlot,
                ResolveDef,
                out bool swapped))
            {
                _inventory.CompleteExternalRemoval(snapshot, playerDef);
                if (swapped)
                {
                    _inventory.SyncCashMirror();
                }

                SyncLivePedPhoneState(record);

                string sentText = playerDef.IsMoneyItem ? InventoryPalette.Cash(snapshot.Amount) : $"{snapshot.Amount}x {playerDef.Label}";
                _ui.Notify(swapped ? $"Ditukar: {playerDef.Label}" : $"Ditaruh: {sentText}", _nowMs);
                return true;
            }

            _ui.Notify("Tas target penuh / berat melebihi batas", _nowMs);
            return false;
        }

        private bool MoveNpcSlot(int fromSlot, int toSlot)
        {
            if (_openHandle == 0 || !_lootByHandle.TryGetValue(_openHandle, out NpcLootRecord record))
            {
                return false;
            }

            return NpcLootEvaluator.MoveNpcSlot(record.Items, fromSlot, toSlot, ResolveDef);
        }

        private void TakeAll()
        {
            if (_openHandle == 0 || !_lootByHandle.TryGetValue(_openHandle, out NpcLootRecord record))
            {
                return;
            }

            List<InventoryItem> loot = record.Items;
            int before = loot.Count;
            int moved = NpcLootEvaluator.TransferAll(
                _inventory.Inventory,
                loot,
                name => _catalog.TryGet(name, out ItemDef def) ? def : null);

            if (moved > 0)
            {
                SyncLivePedDisarmState(record, takenWeaponDef: null);
                SyncLivePedPhoneState(record);
                _inventory.SyncCashMirror();
                _inventory.SaveNow("loot-take-all");
            }

            if (moved == 0 && loot.Count > 0)
            {
                _ui.Notify("Inventory full", _nowMs);
            }
            else if (loot.Count == 0)
            {
                _ui.Notify($"Took all ({moved} stacks)", _nowMs);
                CloseUi(_nowMs);
            }
            else
            {
                _ui.Notify($"Took {moved}/{before} stacks (bag full)", _nowMs);
            }
        }

        private void SyncLivePedDisarmState(NpcLootRecord record, ItemDef takenWeaponDef)
        {
            if (_openIsDeadBody || _openHandle == 0 || record == null)
            {
                return;
            }

            Ped targetPed = Entity.FromHandle(_openHandle) as Ped;
            if (targetPed == null || !targetPed.Exists() || targetPed.IsDead || targetPed.Weapons == null)
            {
                return;
            }

            bool hasRemainingWeapon = false;
            if (record.Items != null)
            {
                for (int i = 0; i < record.Items.Count; i++)
                {
                    InventoryItem entry = record.Items[i];
                    if (entry != null && _catalog.TryGet(entry.DefName, out ItemDef def) && def.IsWeaponType)
                    {
                        hasRemainingWeapon = true;
                        break;
                    }
                }
            }

            try
            {
                if (!hasRemainingWeapon)
                {
                    targetPed.Weapons.RemoveAll();
                    targetPed.Weapons.Select(WeaponHash.Unarmed, true);
                    if (_registry.TryGetState(_openHandle, out NpcTrackedState state))
                    {
                        state.HasWeapon = false;
                    }
                }
                else if (takenWeaponDef != null && takenWeaponDef.WeaponHash != 0)
                {
                    targetPed.Weapons.Remove((WeaponHash)takenWeaponDef.WeaponHash);
                }
            }
            catch (Exception ex)
            {
                _logger?.Warn(ModuleName, $"Failed to disarm surrendered ped {_openHandle}: {ex.Message}");
            }
        }

        private bool IsOpenStillValid()
        {
            if (_openHandle == 0)
            {
                return false;
            }

            Ped playerPed = Game.Player?.Character;
            if (playerPed == null || !playerPed.Exists() || playerPed.IsDead || Game.Player.IsDead)
            {
                return false;
            }

            Ped targetPed = Entity.FromHandle(_openHandle) as Ped;
            if (targetPed == null || !targetPed.Exists() ||
                !NpcLootEvaluator.MatchesLootTarget(true, _openModelHash, targetPed.Model.Hash) ||
                IsPedCarried(_openHandle))
            {
                return false;
            }

            if (_openIsDeadBody)
            {
                if (!targetPed.IsDead && !targetPed.IsInjured)
                {
                    return false;
                }

                Vector3 tPos = targetPed.Position;
                float bodyDist = EvoVMath.Distance(playerPed.Position.X, playerPed.Position.Y, playerPed.Position.Z, tPos.X, tPos.Y, tPos.Z);
                return bodyDist <= NpcLootEvaluator.DeadBodyInteractRangeMeters + UiAutoCloseSlackMeters;
            }

            if (!_registry.TryGetState(_openHandle, out NpcTrackedState state))
            {
                return false;
            }

            if (state.CurrentState != NpcBehaviorState.Surrendered || state.IsDeadOrInjured)
            {
                return false;
            }

            float dist = EvoVMath.Distance(playerPed.Position.X, playerPed.Position.Y, playerPed.Position.Z, state.X, state.Y, state.Z);
            return dist <= NpcLootEvaluator.LootInteractRangeMeters + UiAutoCloseSlackMeters;
        }

        private bool IsBlocked()
        {
            if (_isMenuOpen != null && _isMenuOpen())
            {
                return true;
            }

            return _isCreatorOpen != null && _isCreatorOpen();
        }

        private void SetPrompt(string promptText)
        {
            _promptHandle = 1;
            _activePromptText = promptText ?? string.Empty;

            if (_brain == null ||
                _brain.CurrentContextPrompt.Length == 0 ||
                _brain.CurrentContextPrompt == SearchSurrenderedPrompt ||
                _brain.CurrentContextPrompt == SearchBodyPrompt)
            {
                _brain?.SetContextPrompt(_activePromptText);
            }
        }

        private void ClearPrompt()
        {
            if (_promptHandle == 0)
            {
                return;
            }

            _promptHandle = 0;

            // Only clear our own search hint, never a prompt the brain currently owns.
            if (_brain != null &&
                (_brain.CurrentContextPrompt == SearchSurrenderedPrompt ||
                 _brain.CurrentContextPrompt == SearchBodyPrompt ||
                 _brain.CurrentContextPrompt == _activePromptText))
            {
                _brain.SetContextPrompt(string.Empty);
            }

            _activePromptText = string.Empty;
        }

        private void PruneLoot()
        {
            if (_lootByHandle.Count == 0)
            {
                return;
            }

            _pruneBuffer.Clear();
            foreach (KeyValuePair<int, NpcLootRecord> pair in _lootByHandle)
            {
                bool isActiveTarget = pair.Key == _openHandle || pair.Key == _searchProgress.TargetHandle;
                Ped ped = Entity.FromHandle(pair.Key) as Ped;
                bool pedExists = ped != null && ped.Exists();
                int currentModelHash = pedExists ? ped.Model.Hash : 0;
                bool isDeadOrInjured = pedExists && (ped.IsDead || ped.IsInjured);
                bool isTrackedSurrendered = _registry.TryGetState(pair.Key, out NpcTrackedState state) &&
                                            state.CurrentState == NpcBehaviorState.Surrendered;

                if (NpcLootEvaluator.ShouldPruneLootRecord(
                        pair.Value,
                        pedExists,
                        currentModelHash,
                        isDeadOrInjured,
                        isTrackedSurrendered,
                        isActiveTarget))
                {
                    _pruneBuffer.Add(pair.Key);
                }
            }

            for (int i = 0; i < _pruneBuffer.Count; i++)
            {
                _lootByHandle.Remove(_pruneBuffer[i]);
            }
        }
    }
}
