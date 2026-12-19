using System;
using System.Collections.Generic;
using EvoV.Core;
using EvoV.Diagnostics;
using EvoV.GameBridge;
using EvoV.Inventory;
using EvoV.UI;
using GTA;
using GTA.Math;

namespace EvoV.AI
{
    /// <summary>
    /// Phase-1 NPC looting module. Pre-rolls an ephemeral loot table the first time a
    /// surrendered NPC is seen up close, surfaces a "Press E to search" prompt when the
    /// player is within interaction range, and hands off to <see cref="NpcLootUi"/> on E.
    /// Loot never persists: it lives in a handle-keyed dictionary pruned against the registry.
    /// </summary>
    public sealed class NpcLootModule : IEvoVModule
    {
        private const string ModuleName = "NpcLoot";
        private const string SearchPrompt = "Press E to search";
        private const long LootUiGraceAfterCloseMs = 250;
        private const long CombatSuppressAfterCloseMs = 400;
        private const long SurrenderHoldWhileOpenMs = 1000;
        private const float UiAutoCloseSlackMeters = 2.0f;

        private readonly NpcRegistry _registry;
        private readonly InventoryService _inventory;
        private readonly ItemDefCatalog _catalog;
        private readonly NpcBrainModule _brain;
        private readonly Func<bool> _isMenuOpen;
        private readonly Func<bool> _isCreatorOpen;
        private readonly EvoVLogger _logger;

        private readonly Dictionary<int, List<InventoryItem>> _lootByHandle = new Dictionary<int, List<InventoryItem>>(32);
        private readonly List<int> _pruneBuffer = new List<int>(32);
        private readonly Random _rng = new Random();
        private readonly NpcLootUi _ui;

        private int _openHandle;
        private int _promptHandle;
        private long _uiClosedAtMs;
        private long _combatSuppressUntilMs;
        private long _nowMs;

        public NpcLootModule(
            NpcRegistry registry,
            InventoryService inventory,
            ItemDefCatalog catalog,
            NpcBrainModule brain,
            Func<bool> isMenuOpen = null,
            Func<bool> isCreatorOpen = null,
            EvoVLogger logger = null)
        {
            _registry = registry ?? throw new ArgumentNullException(nameof(registry));
            _inventory = inventory ?? throw new ArgumentNullException(nameof(inventory));
            _catalog = catalog ?? throw new ArgumentNullException(nameof(catalog));
            _brain = brain;
            _isMenuOpen = isMenuOpen;
            _isCreatorOpen = isCreatorOpen;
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

        /// <summary>
        /// Esc keybind path: closes the loot window if open. Runs the same close bookkeeping
        /// as the in-UI Esc handling so a held Esc cannot reopen the pause menu.
        /// </summary>
        public void CloseFromKeybind()
        {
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
            _openHandle = 0;
            _promptHandle = 0;
            _uiClosedAtMs = 0;
            _combatSuppressUntilMs = 0;
        }

        public void OnSandboxExit()
        {
            _lootByHandle.Clear();
            _openHandle = 0;
            _promptHandle = 0;
            _combatSuppressUntilMs = 0;
        }

        public void Update(long nowMs)
        {
            _nowMs = nowMs;

            if (IsOpen)
            {
                HoldSurrenderedNpc(nowMs);
                _ui.UpdateAndDraw(nowMs);
                if (IsOpen && !IsOpenStillValid())
                {
                    CloseUi(nowMs);
                }

                return;
            }

            // Grace window after the window closes: keep the combat mouse controls disabled so
            // the same held click that chose / closed cannot fall through to the weapon.
            if (SuppressCombatDuringGrace(nowMs))
            {
                ClearPrompt();
                return;
            }

            if (IsBlocked() || (_inventory != null && _inventory.IsOpen))
            {
                ClearPrompt();
                return;
            }

            Ped playerPed = Game.Player?.Character;
            if (playerPed == null || !playerPed.Exists() || playerPed.IsDead || Game.Player.IsDead)
            {
                ClearPrompt();
                PruneLoot();
                return;
            }

            if (FindBestCandidate(playerPed, playerPed.Position, nowMs, out int candidateHandle))
            {
                SetPrompt();
                EvoVNatives.DisableControlAction(0, (int)Control.Context, true);
                if (nowMs - _uiClosedAtMs >= LootUiGraceAfterCloseMs &&
                    EvoVNatives.IsDisabledControlJustPressed(0, (int)Control.Context))
                {
                    OpenUi(candidateHandle, nowMs);
                }
            }
            else
            {
                ClearPrompt();
            }
        }

        private bool FindBestCandidate(Ped playerPed, Vector3 playerPos, long nowMs, out int bestHandle)
        {
            float bestDist = float.MaxValue;
            bestHandle = 0;

            foreach (KeyValuePair<int, NpcTrackedState> pair in _registry.States)
            {
                NpcTrackedState state = pair.Value;
                if (state == null)
                {
                    continue;
                }

                float dist = EvoVMath.Distance(playerPos.X, playerPos.Y, playerPos.Z, state.X, state.Y, state.Z);

                // Pre-roll the table a bit before the player can interact, so the first E
                // press never opens an empty window.
                if (NpcLootEvaluator.ShouldPreGenerateLoot(state, dist, nowMs) && !_lootByHandle.ContainsKey(pair.Key))
                {
                    EnsureLootTable(pair.Key);
                }

                if (!NpcLootEvaluator.IsLootCandidate(state, dist, nowMs))
                {
                    continue;
                }

                if (dist < bestDist)
                {
                    Ped target = Entity.FromHandle(pair.Key) as Ped;
                    if (target == null || !target.Exists())
                    {
                        continue;
                    }

                    if (!EvoVNatives.HasEntityClearLosToEntityInFront(playerPed.Handle, pair.Key))
                    {
                        continue;
                    }

                    bestDist = dist;
                    bestHandle = pair.Key;
                }
            }

            return bestHandle != 0;
        }

        private void EnsureLootTable(int handle)
        {
            if (_lootByHandle.ContainsKey(handle))
            {
                return;
            }

            IReadOnlyList<ItemDef> defs = _catalog.GetAll();
            List<InventoryItem> loot = NpcLootEvaluator.GenerateLoot(defs, _rng);

            // Materialize the NPC's carried cash once into their loot bag and zero the native
            // ped money + extortion drop flag so the same cash can never be dropped twice.
            if (_registry.TryGetState(handle, out NpcTrackedState state) &&
                !state.CashDroppedForExtortion &&
                state.PedMoney > 0 &&
                _catalog.TryGet(ItemDef.NameCash, out _))
            {
                int cashSlot = NpcLootEvaluator.FirstFreeLootSlot(loot);
                if (cashSlot >= 0)
                {
                    int amount = state.PedMoney;
                    loot.Add(new InventoryItem
                    {
                        DefName = ItemDef.NameCash,
                        Slot = cashSlot,
                        Amount = amount
                    });
                    state.PedMoney = 0;
                    state.PendingExtortionDropAmount = 0;
                    state.CashDroppedForExtortion = true;
                    EvoVNatives.SetPedMoney(handle, 0);
                }
            }

            _lootByHandle[handle] = loot;
            _logger?.Debug(ModuleName, $"Rolled loot for ped {handle}.");
        }

        private IReadOnlyList<InventoryItem> GetOpenLoot()
        {
            if (_openHandle != 0 && _lootByHandle.TryGetValue(_openHandle, out List<InventoryItem> list))
            {
                return list;
            }

            return Array.Empty<InventoryItem>();
        }

        /// <summary>
        /// NPC cash for the header money box, summed live from the open NPC's loot bag; -1 hides the box.
        /// </summary>
        private int GetOpenNpcMoney()
        {
            if (_openHandle != 0 && _lootByHandle.TryGetValue(_openHandle, out List<InventoryItem> list))
            {
                return NpcLootEvaluator.GetTotalAmount(list, ItemDef.NameCash);
            }

            return -1;
        }

        private void OpenUi(int handle, long nowMs)
        {
            if (handle == 0 || !_registry.TryGetState(handle, out NpcTrackedState state))
            {
                return;
            }

            if (!_lootByHandle.ContainsKey(handle))
            {
                EnsureLootTable(handle);
            }

            _openHandle = handle;
            _ui.ResetInputState();
            _ui.SetTitle(BuildTitle(handle));

            // Latch the robbery window so the brain/carry modules do not re-roll this NPC.
            state.RecentRobberyUntilMs = Math.Max(state.RecentRobberyUntilMs, nowMs + NpcLootEvaluator.LootRobberyLatchMs);

            // Pin the surrender while the window is open. The aim-threat refresh cannot run
            // here because Aim is disabled by the UI, so without this the 8000ms surrender /
            // 9000ms extortion windows expire mid-loot and force the window to auto-close.
            long holdUntil = nowMs + SurrenderHoldWhileOpenMs;
            state.SurrenderLockedUntilMs = Math.Max(state.SurrenderLockedUntilMs, holdUntil);
            state.StateExpiresAtMs = Math.Max(state.StateExpiresAtMs, holdUntil);

            ClearPrompt();
            _logger?.Debug(ModuleName, $"Loot window opened for ped {handle}.");
        }

        /// <summary>
        /// Keeps the open NPC surrendered while the player is searching, refreshing the lock so
        /// neither the surrender nor the extortion expiry can pull it out of the pose.
        /// </summary>
        private void HoldSurrenderedNpc(long nowMs)
        {
            if (_openHandle == 0 || !_registry.TryGetState(_openHandle, out NpcTrackedState state))
            {
                return;
            }

            long holdUntil = nowMs + SurrenderHoldWhileOpenMs;
            state.SurrenderLockedUntilMs = Math.Max(state.SurrenderLockedUntilMs, holdUntil);
            state.StateExpiresAtMs = Math.Max(state.StateExpiresAtMs, holdUntil);
        }

        private bool SuppressCombatDuringGrace(long nowMs) =>
            EvoVUiCanvas.SuppressCombatDuringGrace(ref _combatSuppressUntilMs, nowMs);

        private static string BuildTitle(int handle)
        {
            Ped ped = Entity.FromHandle(handle) as Ped;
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
            _uiClosedAtMs = nowMs;
            _combatSuppressUntilMs = nowMs + CombatSuppressAfterCloseMs;
            _ui.ResetInputState();
            PruneLoot();
            _logger?.Debug(ModuleName, "Loot window closed.");
        }

        private ItemDef ResolveDef(string name)
        {
            return _catalog.TryGet(name, out ItemDef def) ? def : null;
        }

        private bool TransferNpcToPlayer(int npcSlot, int targetPlayerSlot)
        {
            if (_openHandle == 0 || !_lootByHandle.TryGetValue(_openHandle, out List<InventoryItem> loot))
            {
                return false;
            }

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

                string takenText = npcDef.IsMoneyItem ? InventoryPalette.Cash(amount) : $"{amount}x {npcDef.Label}";
                _ui.Notify(swapped ? $"Ditukar: {npcDef.Label}" : $"Diambil: {takenText}", _nowMs);
                return true;
            }

            _ui.Notify("Tas penuh / berat melebihi batas", _nowMs);
            return false;
        }

        private bool TransferPlayerToNpc(int playerSlot, int targetNpcSlot)
        {
            if (_openHandle == 0 || !_lootByHandle.TryGetValue(_openHandle, out List<InventoryItem> loot))
            {
                return false;
            }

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

                string sentText = playerDef.IsMoneyItem ? InventoryPalette.Cash(snapshot.Amount) : $"{snapshot.Amount}x {playerDef.Label}";
                _ui.Notify(swapped ? $"Ditukar: {playerDef.Label}" : $"Ditaruh: {sentText}", _nowMs);
                return true;
            }

            _ui.Notify("Tas target penuh / berat melebihi batas", _nowMs);
            return false;
        }

        private bool MoveNpcSlot(int fromSlot, int toSlot)
        {
            if (_openHandle == 0 || !_lootByHandle.TryGetValue(_openHandle, out List<InventoryItem> loot))
            {
                return false;
            }

            return NpcLootEvaluator.MoveNpcSlot(loot, fromSlot, toSlot, ResolveDef);
        }

        private void TakeAll()
        {
            if (_openHandle == 0 || !_lootByHandle.TryGetValue(_openHandle, out List<InventoryItem> loot))
            {
                return;
            }

            int before = loot.Count;
            int moved = NpcLootEvaluator.TransferAll(
                _inventory.Inventory,
                loot,
                name => _catalog.TryGet(name, out ItemDef def) ? def : null);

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
            if (moved > 0)
            {
                _inventory.SyncCashMirror();
                _inventory.SaveNow("loot-take-all");
            }
        }

        private bool IsOpenStillValid()
        {
            if (_openHandle == 0)
            {
                return false;
            }

            if (!_registry.TryGetState(_openHandle, out NpcTrackedState state))
            {
                return false;
            }

            if (state.CurrentState != NpcBehaviorState.Surrendered || state.IsDeadOrInjured)
            {
                return false;
            }

            Ped playerPed = Game.Player?.Character;
            if (playerPed == null || !playerPed.Exists())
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

        private void SetPrompt()
        {
            _promptHandle = 1;

            if (_brain == null || _brain.CurrentContextPrompt.Length == 0)
            {
                _brain?.SetContextPrompt(SearchPrompt);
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
            if (_brain != null && _brain.CurrentContextPrompt == SearchPrompt)
            {
                _brain.SetContextPrompt(string.Empty);
            }
        }

        private void PruneLoot()
        {
            if (_lootByHandle.Count == 0)
            {
                return;
            }

            _pruneBuffer.Clear();
            foreach (KeyValuePair<int, List<InventoryItem>> pair in _lootByHandle)
            {
                if (pair.Key == _openHandle)
                {
                    continue;
                }

                if (!_registry.TryGetState(pair.Key, out NpcTrackedState state) ||
                    state.IsDeadOrInjured ||
                    state.CurrentState != NpcBehaviorState.Surrendered)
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
