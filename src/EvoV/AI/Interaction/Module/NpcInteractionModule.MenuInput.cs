using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using System.Windows.Forms;
using EvoV.Core;
using EvoV.Diagnostics;
using EvoV.GameBridge;
using EvoV.Inventory;
using EvoV.Phone;
using EvoV.UI;
using GTA;
using GTA.Math;

namespace EvoV.AI
{
    public sealed partial class NpcInteractionModule
    {
        public bool TryHandleVehicleTriggerKey(Keys key)
        {
            if (key != Keys.G || IsOpen || _pendingAi != null || _hasHigherPriorityPrompt())
            {
                return false;
            }

            Ped player = Game.Player?.Character;
            if (player == null || !player.Exists() || player.IsDead || !player.IsInVehicle())
            {
                return false;
            }

            if (_candidatePed == null || !_candidatePed.Exists() || _candidatePed.IsDead)
            {
                ScanClosestInteractablePed(player);
            }

            if (_candidatePed == null || !_candidatePed.Exists() || _candidatePed.IsDead)
            {
                return false;
            }

            OpenMenuForPed(_candidatePed, player);
            CurrentContextPrompt = null;
            return true;
        }

        public bool HandleKeyDown(Keys key, bool shift = false)
        {
            if (IsTypingChat)
            {
                return HandleChatTypingKeyDown(key, shift);
            }

            if (IsPickingGive)
            {
                return HandleGivePickerKeyDown(key);
            }

            if (IsPickingTrade)
            {
                return HandleTradePickerKeyDown(key);
            }

            if (IsHagglingTrade)
            {
                return HandleTradeHaggleKeyDown(key);
            }

            if (IsConfirmingAiTrade)
            {
                return HandleAiTradeConfirmKeyDown(key);
            }

            if (!IsOpen || _activeMenuEntries.Count == 0)
            {
                return false;
            }

            switch (key)
            {
                case Keys.Up:
                    _selectedIndex = (_selectedIndex - 1 + _activeMenuEntries.Count) % _activeMenuEntries.Count;
                    return true;

                case Keys.Down:
                    _selectedIndex = (_selectedIndex + 1) % _activeMenuEntries.Count;
                    return true;

                case Keys.Right:
                    if (_selectedIndex >= 0 && _selectedIndex < _activeMenuEntries.Count && _activeMenuEntries[_selectedIndex].IsSubmenu)
                    {
                        SelectMenuEntry(_selectedIndex);
                        return true;
                    }

                    return false;

                case Keys.Left:
                    if (_activeMenuCategory != NpcMenuCategory.Root)
                    {
                        _activeMenuCategory = NpcMenuCategory.Root;
                        RefreshVisibleMenuEntries();
                        return true;
                    }

                    return false;

                case Keys.Enter:
                    SelectMenuEntry(_selectedIndex);
                    return true;

                case Keys.G:
                    if (Game.Player?.Character != null && Game.Player.Character.IsInVehicle())
                    {
                        CloseMenu(suppressCombat: false);
                        return true;
                    }

                    return false;

                case Keys.D1:
                case Keys.NumPad1:
                    return TryExecuteQuickSlot(0);

                case Keys.D2:
                case Keys.NumPad2:
                    return TryExecuteQuickSlot(1);

                case Keys.D3:
                case Keys.NumPad3:
                    return TryExecuteQuickSlot(2);

                case Keys.D4:
                case Keys.NumPad4:
                    return TryExecuteQuickSlot(3);

                case Keys.D5:
                case Keys.NumPad5:
                    return TryExecuteQuickSlot(4);

                case Keys.D6:
                case Keys.NumPad6:
                    return TryExecuteQuickSlot(5);

                case Keys.D7:
                case Keys.NumPad7:
                    return TryExecuteQuickSlot(6);

                case Keys.D8:
                case Keys.NumPad8:
                    return TryExecuteQuickSlot(7);

                case Keys.D9:
                case Keys.NumPad9:
                    return TryExecuteQuickSlot(8);

                case Keys.Escape:
                case Keys.Back:
                    if (_activeMenuCategory != NpcMenuCategory.Root)
                    {
                        _activeMenuCategory = NpcMenuCategory.Root;
                        RefreshVisibleMenuEntries();
                        return true;
                    }

                    CloseMenu(suppressCombat: true);
                    return true;

                default:
                    return false;
            }
        }

        private bool HandleGivePickerKeyDown(Keys key)
        {
            switch (key)
            {
                case Keys.Up:
                    _giveSelectedIndex = (_giveSelectedIndex - 1 + _giveChoices.Count) % _giveChoices.Count;
                    return true;

                case Keys.Down:
                    _giveSelectedIndex = (_giveSelectedIndex + 1) % _giveChoices.Count;
                    return true;

                case Keys.Enter:
                    ExecuteGiveChoice(_giveSelectedIndex);
                    return true;

                case Keys.D1:
                case Keys.NumPad1:
                    return TryExecuteGiveSlot(0);

                case Keys.D2:
                case Keys.NumPad2:
                    return TryExecuteGiveSlot(1);

                case Keys.D3:
                case Keys.NumPad3:
                    return TryExecuteGiveSlot(2);

                case Keys.D4:
                case Keys.NumPad4:
                    return TryExecuteGiveSlot(3);

                case Keys.D5:
                case Keys.NumPad5:
                    return TryExecuteGiveSlot(4);

                case Keys.D6:
                case Keys.NumPad6:
                    return TryExecuteGiveSlot(5);

                case Keys.Escape:
                case Keys.Back:
                    _isPickingGive = false;
                    _giveChoices = Array.Empty<NpcGiveChoice>();
                    _giveSelectedIndex = 0;
                    return true;

                default:
                    return false;
            }
        }

        private bool TryExecuteGiveSlot(int index)
        {
            if (index < 0 || index >= _giveChoices.Count)
            {
                return false;
            }

            ExecuteGiveChoice(index);
            return true;
        }

        private bool HandleChatTypingKeyDown(Keys key, bool shift)
        {
            if (key == Keys.Escape)
            {
                CloseMenu(suppressCombat: true);
                return true;
            }

            if (key == Keys.Enter)
            {
                string message = (_chatBuffer ?? string.Empty).Trim();
                if (!string.IsNullOrEmpty(message))
                {
                    SubmitFreeChat(message);
                }
                else
                {
                    CloseMenu(suppressCombat: true);
                }

                return true;
            }

            if (key == Keys.Back)
            {
                if (_chatBuffer.Length > 0)
                {
                    _chatBuffer = _chatBuffer.Substring(0, _chatBuffer.Length - 1);
                }

                return true;
            }

            char ch = MapKeyToAscii(key, shift);
            if (ch != '\0' && _chatBuffer.Length < MaxChatInputLength)
            {
                _chatBuffer += ch;
            }

            // Swallow all keys while typing so gameplay hotkeys never trigger mid-sentence.
            return true;
        }


        private void DrawOverlay(long nowMs)
        {
            string badge = NpcAiChatEngine.FormatProviderBadge(
                _config != null && _config.EnableAiNpcChat,
                _config?.AiProvider,
                _config?.AiApiKey);

            IReadOnlyList<NpcChatTurn> history = null;
            if (IsTypingChat && _activePed != null && _chatHistoryByPed.TryGetValue(_activePed.Handle, out List<NpcChatTurn> list))
            {
                history = list;
            }

            NpcContextSnapshot displaySnapshot = _activeSnapshot ?? _pendingAiTradeSnapshot ?? _pendingAi?.Snapshot;
            float questDist = -1f;
            if (_activeQuest != null && _activeQuest.Type == NpcQuestType.EscortToZone)
            {
                Ped p = Game.Player?.Character;
                if (p != null && p.Exists())
                {
                    questDist = Vector3.Distance(p.Position, new Vector3(_activeQuest.DestX, _activeQuest.DestY, _activeQuest.DestZ));
                }
            }

            bool menuVisible = IsOpen && !IsTypingChat && !IsPickingGive && !IsPickingTrade && !IsHagglingTrade && !IsConfirmingAiTrade;
            bool hasMenuAnchor = false;
            float menuAnchorX = 0f;
            float menuAnchorY = 0f;
            if (menuVisible && _activePed != null && _activePed.Exists())
            {
                hasMenuAnchor = TryProjectPedAnchor(_activePed, out menuAnchorX, out menuAnchorY);
            }

            bool showWorldPrompt = false;
            float promptAnchorX = 0f;
            float promptAnchorY = 0f;
            string promptKey = "E";
            string promptTitle = string.Empty;
            string promptSubtitle = string.Empty;
            WorldPromptTone promptTone = WorldPromptTone.Primary;
            Ped curPlayer = Game.Player?.Character;
            bool curInVeh = curPlayer != null && curPlayer.Exists() && curPlayer.IsInVehicle();

            if (!IsOpen && _pendingAi == null && !_isBlocked() && !_hasHigherPriorityPrompt() &&
                _candidatePed != null && _candidatePed.Exists() && (!curInVeh || !_candidatePed.IsDead) &&
                TryProjectPedAnchor(_candidatePed, out promptAnchorX, out promptAnchorY))
            {
                showWorldPrompt = true;
                promptKey = curInVeh ? "G" : "E";
                promptTitle = !string.IsNullOrWhiteSpace(_candidateShortName)
                    ? _candidateShortName
                    : NpcInteractionLabels.ArchetypeName(_candidateArchetype);

                bool promptIsCompanion = _companions.ContainsKey(_candidatePed.Handle);
                bool candDead = _candidatePed.IsDead;
                bool candSurrendered = false;
                bool candRestrained = false;
                bool candWounded = false;
                if (_npcRegistry != null && _npcRegistry.States.TryGetValue(_candidatePed.Handle, out NpcTrackedState candTracked))
                {
                    candSurrendered = candTracked.CurrentState == NpcBehaviorState.Surrendered;
                    candRestrained = candTracked.CurrentState == NpcBehaviorState.Restrained;
                    candWounded = !candDead && candTracked.IsDeadOrInjured;
                }

                NpcRelationshipStage relStage = GetPedRelationshipStage(_candidatePed.Handle);
                NpcMood candMood = _moodByPedHandle.TryGetValue(_candidatePed.Handle, out NpcMood storedCandMood)
                    ? storedCandMood
                    : NpcMood.Neutral;

                if (candDead)
                {
                    promptSubtitle = "Tewas";
                    promptTone = WorldPromptTone.Warning;
                }
                else if (candRestrained)
                {
                    promptSubtitle = "Terikat";
                    promptTone = WorldPromptTone.Warning;
                }
                else if (candSurrendered)
                {
                    promptSubtitle = "Menyerah";
                    promptTone = WorldPromptTone.Warning;
                }
                else if (candWounded)
                {
                    promptSubtitle = "Terluka";
                    promptTone = WorldPromptTone.Warning;
                }
                else if (relStage == NpcRelationshipStage.Partner)
                {
                    promptSubtitle = _candidateIsInSameVehicle ? "Pacar | Penumpang" : "Pacar";
                    promptTone = WorldPromptTone.Safehouse;
                }
                else if (relStage == NpcRelationshipStage.Crush)
                {
                    promptSubtitle = _candidateIsInSameVehicle ? "Gebetan | Penumpang" : "Gebetan";
                    promptTone = WorldPromptTone.Primary;
                }
                else if (_candidateIsInSameVehicle)
                {
                    promptSubtitle = "Penumpang";
                    promptTone = promptIsCompanion ? WorldPromptTone.Safehouse : WorldPromptTone.Primary;
                }
                else if (promptIsCompanion)
                {
                    promptSubtitle = "Pendamping";
                    promptTone = WorldPromptTone.Safehouse;
                }
                else
                {
                    promptSubtitle = string.Empty;
                    promptTone = candMood == NpcMood.Hostile ? WorldPromptTone.Warning : WorldPromptTone.Primary;
                }
            }

            _ui.Draw(
                nowMs,
                isMenuOpen: menuVisible,
                isTypingChat: IsTypingChat,
                isPickingGive: IsPickingGive,
                isWaitingAi: _pendingAi != null,
                chatBuffer: _chatBuffer,
                providerBadge: badge,
                recentHistory: history,
                snapshot: displaySnapshot,
                menuEntries: _activeMenuEntries,
                activeCategory: _activeMenuCategory,
                selectedIndex: _selectedIndex,
                hasWorldAnchor: hasMenuAnchor,
                worldAnchorX: menuAnchorX,
                worldAnchorY: menuAnchorY,
                showWorldPrompt: showWorldPrompt,
                worldPromptKey: promptKey,
                worldPromptTitle: promptTitle,
                worldPromptSubtitle: promptSubtitle,
                worldPromptTone: promptTone,
                promptAnchorX: promptAnchorX,
                promptAnchorY: promptAnchorY,
                giveChoices: _giveChoices,
                giveSelectedIndex: _giveSelectedIndex,
                activeQuest: _activeQuest,
                questDistanceMeters: questDist,
                isPickingTrade: IsPickingTrade,
                tradeChoices: _tradeChoices,
                tradeSelectedIndex: _tradeSelectedIndex,
                isHagglingTrade: IsHagglingTrade,
                activeTradeChoice: _activeTradeChoice,
                activeTradePrice: _activeTradeCurrentPrice,
                activeTradePatience: _activeTradePatience,
                haggleSelectedIndex: _haggleSelectedIndex,
                isConfirmingAiTrade: IsConfirmingAiTrade,
                pendingAiTrade: _pendingAiTrade,
                aiTradeSnapshot: _pendingAiTradeSnapshot,
                aiTradeConfirmSelectedIndex: _aiTradeConfirmSelectedIndex);
        }

        private static bool TryProjectPedAnchor(Ped ped, out float canvasX, out float canvasY)
        {
            canvasX = 0f;
            canvasY = 0f;
            if (ped == null || !ped.Exists())
            {
                return false;
            }

            try
            {
                Vector3 worldPos;
                try
                {
                    worldPos = ped.Bones[Bone.SkelSpine3].Position + new Vector3(0f, 0f, 0.22f);
                }
                catch
                {
                    worldPos = ped.Position + new Vector3(0f, 0f, 0.62f);
                }

                if (!EvoVNatives.TryWorld3DToScreen2D(worldPos.X, worldPos.Y, worldPos.Z, out float sx, out float sy))
                {
                    return false;
                }

                float screenW = 1080f * Math.Max(1f, LemonUI.Tools.GameScreen.AspectRatio);
                canvasX = sx * screenW;
                canvasY = sy * 1080f;
                return true;
            }
            catch
            {
                return false;
            }
        }

        private void UpdateTypingMode(Ped player)
        {
            if (_activePed == null || !_activePed.Exists() || !IsPedStillInteractableForOpenMenu(_activePed, player, extraRange: 1.5f))
            {
                CloseMenu(suppressCombat: false);
                return;
            }

            ApplyInteractionSlowMo(true);

            // Disable all gameplay controls while typing so WASD/E/F/R/G/T never leak into GTA V
            for (int i = 0; i < AllControls.Length; i++)
            {
                EvoVNatives.DisableControlAction(0, (int)AllControls[i], true);
            }
        }

        private void UpdateOpenMenu(Ped player)
        {
            Ped trackedPed = IsConfirmingAiTrade ? _pendingAiTradePed : _activePed;
            float extraRange = IsConfirmingAiTrade ? 2.5f : 0f;
            if (trackedPed == null || !trackedPed.Exists() || !IsPedStillInteractableForOpenMenu(trackedPed, player, extraRange))
            {
                CloseMenu(suppressCombat: false);
                return;
            }

            ApplyInteractionSlowMo(true);

            // Disable conflicting weapon wheel / phone / pause controls while choosing a command
            EvoVNatives.DisableControlAction(0, (int)GTA.Control.Phone, true);
            EvoVNatives.DisableControlAction(0, (int)GTA.Control.SelectWeapon, true);
            EvoVNatives.DisableControlAction(0, (int)GTA.Control.WeaponWheelNext, true);
            EvoVNatives.DisableControlAction(0, (int)GTA.Control.WeaponWheelPrev, true);
            EvoVNatives.DisableControlAction(0, (int)GTA.Control.FrontendPauseAlternate, true);

            // Allow closing with E when on foot (inside vehicle, [G] closes via HandleKeyDown so [E] stays horn)
            if (!player.IsInVehicle() && EvoVNatives.IsDisabledControlJustPressed(0, (int)GTA.Control.Context))
            {
                CloseMenu(suppressCombat: false);
            }
        }


        private bool TryExecuteQuickSlot(int index)
        {
            if (index < 0 || index >= _activeMenuEntries.Count)
            {
                return false;
            }

            SelectMenuEntry(index);
            return true;
        }

        private void SelectMenuEntry(int index)
        {
            if (!IsOpen || index < 0 || index >= _activeMenuEntries.Count)
            {
                return;
            }

            NpcMenuEntry entry = _activeMenuEntries[index];
            if (entry.IsBack)
            {
                _activeMenuCategory = NpcMenuCategory.Root;
                RefreshVisibleMenuEntries();
                return;
            }

            if (entry.IsSubmenu)
            {
                _activeMenuCategory = entry.TargetCategory;
                RefreshVisibleMenuEntries();
                return;
            }

            ExecuteSelectedCommand(entry.Option);
        }

        private void ExecuteSelectedCommand(NpcCommandOption chosen)
        {
            if (!IsOpen)
            {
                return;
            }

            Ped player = Game.Player?.Character;
            Ped target = _activePed;
            if (player == null || !player.Exists() || target == null || !target.Exists())
            {
                CloseMenu(suppressCombat: false);
                return;
            }
            if (chosen.Intent == NpcCommandIntent.Frisk)
            {
                NpcContextSnapshot friskSnap = BuildContextSnapshot(target, player);
                CloseMenu(suppressCombat: false);

                bool started = _tryBeginFrisk != null && _tryBeginFrisk(player, target, _lastNowMs);
                if (!started)
                {
                    _ui.ShowDialogue(
                        NpcInteractionLabels.FormatSpeakerTitle(friskSnap),
                        "Tidak ada barang lagi yang bisa digeledah.",
                        _lastNowMs,
                        "KOSONG",
                        false);
                }

                return;
            }

            if (chosen.Intent == NpcCommandIntent.RestrainToggle)
            {
                CloseMenu(suppressCombat: false);
                _tryToggleRestrain?.Invoke();
                return;
            }

            if (chosen.Intent == NpcCommandIntent.CarryBody)
            {
                CloseMenu(suppressCombat: false);
                _tryToggleCarry?.Invoke();
                return;
            }

            if (chosen.Intent == NpcCommandIntent.FreeChat)
            {
                _isTypingChat = true;
                _chatBuffer = string.Empty;
                return;
            }

            if (chosen.Intent == NpcCommandIntent.Trade)
            {
                OpenTradePicker(target, _activeSnapshot);
                return;
            }

            if (chosen.Intent == NpcCommandIntent.SpendIntimateTime)
            {
                NpcContextSnapshot intimateSnap = BuildContextSnapshot(target, player);
                CloseMenu(suppressCombat: false);
                TryStartIntimateTime(target, intimateSnap, _lastNowMs);
                return;
            }

            if (chosen.Intent == NpcCommandIntent.GiveOffer)
            {
                IReadOnlyList<NpcGiveChoice> choices = BuildGiveChoices();
                if (choices.Count == 0)
                {
                    string speaker = NpcInteractionLabels.FormatSpeakerTitle(_activeSnapshot);
                    _ui.ShowDialogue(speaker, "Tas dan uang tunaimu sedang kosong.", _lastNowMs, "TAS KOSONG", false);
                    CloseMenu(suppressCombat: false);
                    return;
                }

                _giveChoices = choices;
                _giveSelectedIndex = 0;
                _isPickingGive = true;
                return;
            }

            if (chosen.Intent == NpcCommandIntent.SaveContact)
            {
                NpcContextSnapshot saveSnap = BuildContextSnapshot(target, player);
                bool saved = SavePedAsPhoneContact(target, saveSnap, pushWelcomeSms: true);
                string speaker = NpcInteractionLabels.FormatSpeakerTitle(saveSnap);
                _ui.ShowDialogue(
                    speaker,
                    saved ? "Oke, nomor saya sudah masuk HP kamu. Hubungi kapan saja!" : "HP tidak tersedia saat ini.",
                    _lastNowMs,
                    saved ? "KONTAK DISIMPAN" : null,
                    false);
                CloseMenu(suppressCombat: false);
                return;
            }

            if (chosen.Intent == NpcCommandIntent.CancelQuest)
            {
                if (_activeQuest != null && _activeQuest.GiverPedHandle == target.Handle)
                {
                    NpcContextSnapshot cancelSnap = BuildContextSnapshot(target, player);
                    _activeQuest = null;
                    int curTrust = _trustByPedHandle.TryGetValue(target.Handle, out int et) ? et : 0;
                    _trustByPedHandle[target.Handle] = NpcInteractionEngine.ClampTrust(curTrust - 5);
                    _ui.ShowDialogue(
                        NpcInteractionLabels.FormatSpeakerTitle(cancelSnap),
                        "Yah, tidak apa-apa kalau kamu lagi sibuk. Lain kali saja ya.",
                        _lastNowMs,
                        "MISI DIBATALKAN",
                        true);
                }

                CloseMenu(suppressCombat: false);
                return;
            }

            if (chosen.Intent == NpcCommandIntent.AskForJob)
            {
                NpcContextSnapshot jobSnap = BuildContextSnapshot(target, player);
                CloseMenu(suppressCombat: false);

                if (_activeQuest != null)
                {
                    _ui.ShowDialogue(
                        NpcInteractionLabels.FormatSpeakerTitle(jobSnap),
                        "Selesaikan dulu misi yang sedang kamu jalankan ya.",
                        _lastNowMs,
                        null,
                        false);
                    return;
                }

                bool aiReady = _config != null && _config.EnableAiNpcChat &&
                    NpcAiChatEngine.FormatProviderBadge(_config.EnableAiNpcChat, _config.AiProvider, _config.AiApiKey)
                        .StartsWith("AI:", StringComparison.OrdinalIgnoreCase);

                if (aiReady)
                {
                    IReadOnlyList<NpcChatTurn> historyCopy = GetHistoryCopy(target.Handle);
                    string prompt = "[AKSI PEMAIN] Pemain bertanya apakah kamu butuh bantuan atau ada misi spontan kecil yang bisa dikerjakan. Tawarkan 1 misi (action OFFER_QUEST) yang sesuai situasi & identitasmu.";
                    Task<NpcAiChatResult> task = _aiClient.SendChatAsync(_config, jobSnap, historyCopy, prompt, _rng.Next(0, 100));
                    _pendingAi = new PendingAiRequest
                    {
                        TargetPed = target,
                        Snapshot = jobSnap,
                        PlayerMessage = "Ada yang bisa saya bantu?",
                        Task = task
                    };
                }
                else
                {
                    NpcQuestOffer offer = NpcInteractionEngine.GenerateOfflineQuestOffer(jobSnap, _rng.Next(0, 100));
                    string offerReply = offer.RewardCash > 0
                        ? $"Kebetulan banget! {offer.Description}. Kalau beres saya kasih ${offer.RewardCash}."
                        : $"Lagi kepepet banget nih... {offer.Description}. Kalau kamu bantu, saya nggak bakal lupa jasamu!";
                    var jobOutcome = new NpcInteractionOutcome(
                        offerReply,
                        "GENERIC_YES",
                        NpcCommandIntent.OfferQuest,
                        trustDelta: 2,
                        updatedMood: NpcMood.Friendly,
                        questOffer: offer);
                    ApplyOutcome(target, player, jobSnap, jobOutcome, isHostileCommand: false, usedLiveAi: false);
                }

                return;
            }

            NpcContextSnapshot snapshot = BuildContextSnapshot(target, player);
            if (chosen.Intent == NpcCommandIntent.Intimidate &&
                _zoneHeatTracker != null &&
                _zoneHeatTracker.IsGlobalCooldownActive(_lastNowMs, out long remMs))
            {
                int sec = Math.Max(1, (int)Math.Ceiling(remMs / 1000.0));
                _ui.ShowDialogue("EvoV", $"Tunggu {sec} detik sebelum mengancam target lain.", _lastNowMs, "COOLDOWN", isHostile: false);
                CloseMenu(suppressCombat: false);
                return;
            }

            NpcInteractionOutcome outcome = NpcInteractionEngine.EvaluateCommand(snapshot, chosen.Intent, _rng.Next(0, 100));

            ApplyOutcome(target, player, snapshot, outcome, chosen.IsHostile, usedLiveAi: false, isIntimidateAction: chosen.Intent == NpcCommandIntent.Intimidate);
            CloseMenu(suppressCombat: false);
        }

        private IReadOnlyList<NpcGiveChoice> BuildGiveChoices()
        {
            var list = new List<NpcGiveChoice>(6);
            if (_inventoryService == null)
            {
                return list;
            }

            int cash = _inventoryService.GetCashTotal();
            if (cash >= 50)
            {
                list.Add(new NpcGiveChoice(isCash: true, slot: -1, defName: ItemDef.NameCash, label: "Beri Uang $50", amount: 50));
            }

            if (cash >= 200)
            {
                list.Add(new NpcGiveChoice(isCash: true, slot: -1, defName: ItemDef.NameCash, label: "Beri Uang $200", amount: 200));
            }

            InventoryData inv = _inventoryService.Inventory;
            ItemDefCatalog catalog = _inventoryService.Catalog;
            if (inv?.Items == null || inv.Items.Count == 0)
            {
                return list;
            }

            // Pass 1: consumables first (water, burger, snack, bandage, medkit, etc.)
            AddGiveItemsByFilter(list, inv.Items, catalog, consumablesOnly: true);
            // Pass 2: other non-weapon, non-cash items
            if (list.Count < 6)
            {
                AddGiveItemsByFilter(list, inv.Items, catalog, consumablesOnly: false);
            }

            return list;
        }

        private void AddGiveItemsByFilter(
            List<NpcGiveChoice> targetList,
            List<InventoryItem> items,
            ItemDefCatalog catalog,
            bool consumablesOnly)
        {
            for (int i = 0; i < items.Count && targetList.Count < 6; i++)
            {
                InventoryItem item = items[i];
                if (item == null || item.Amount <= 0 || string.IsNullOrWhiteSpace(item.DefName))
                {
                    continue;
                }

                if (string.Equals(item.DefName, ItemDef.NameCash, StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }

                if (_inventoryService.IsSlotEquipped(item.Slot))
                {
                    continue;
                }

                ItemDef def = null;
                catalog?.TryGet(item.DefName, out def);
                bool isConsumable = def != null && string.Equals(def.Type, ItemDef.TypeConsumable, StringComparison.OrdinalIgnoreCase);
                bool isWeapon = def != null && string.Equals(def.Type, ItemDef.TypeWeapon, StringComparison.OrdinalIgnoreCase);

                if (consumablesOnly && !isConsumable)
                {
                    continue;
                }

                if (!consumablesOnly && (isConsumable || isWeapon))
                {
                    continue;
                }

                string label = (def != null && !string.IsNullOrWhiteSpace(def.Label)) ? def.Label : item.DefName;
                string display = $"{label} (x{item.Amount})";
                int heal = def != null ? Math.Max(def.HealAmount, def.HungerAmount > 0 ? 15 : 0) : 0;
                targetList.Add(new NpcGiveChoice(false, item.Slot, item.DefName, display, 1, heal));
            }
        }

        private void ExecuteGiveChoice(int index)
        {
            if (!IsPickingGive || index < 0 || index >= _giveChoices.Count)
            {
                return;
            }

            Ped player = Game.Player?.Character;
            Ped target = _activePed;
            if (player == null || !player.Exists() || target == null || !target.Exists() || _inventoryService == null)
            {
                CloseMenu(suppressCombat: false);
                return;
            }

            NpcGiveChoice choice = _giveChoices[index];
            bool transferred = choice.IsCash
                ? _inventoryService.ApplyCashDelta(-choice.Amount, "give-npc-cash")
                : _inventoryService.TransferSlotToNpc(choice.Slot, choice.Amount);

            if (!transferred)
            {
                CloseMenu(suppressCombat: false);
                return;
            }

            // If player gave cash, add it to the ped's pocket; if item, add to NPC's own inventory and heal if consumable.
            try
            {
                if (choice.IsCash)
                {
                    int pedMoney = EvoVNatives.GetPedMoney(target.Handle);
                    EvoVNatives.SetPedMoney(target.Handle, pedMoney + choice.Amount);
                    if (_assignedTasksByPedHandle.TryGetValue(target.Handle, out NpcAssignedTaskRecord taskRec))
                    {
                        taskRec.PaidSoFar += choice.Amount;
                    }
                }
                else
                {
                    NpcArchetype arch = ResolveArchetype(target);
                    Dictionary<string, int> pocket = GetOrInitNpcInventory(target.Handle, unchecked((uint)target.Model.Hash), arch);
                    pocket[choice.DefName] = (pocket.TryGetValue(choice.DefName, out int curQty) ? curQty : 0) + choice.Amount;

                    if (choice.HealAmount > 0 && target.Health < target.MaxHealth)
                    {
                        target.Health = Math.Min(target.MaxHealth, target.Health + choice.HealAmount);
                    }
                }
            }
            catch
            {
                // Non-fatal
            }

            NpcContextSnapshot snapshot = BuildContextSnapshot(target, player);
            ApplyGiftAffectionBonus(target, snapshot, choice.IsCash, choice.Amount);
            IReadOnlyList<NpcChatTurn> historyCopy = GetHistoryCopy(target.Handle);
            string cleanItemLabel = choice.Label;
            int parenIdx = cleanItemLabel.IndexOf(" (x", StringComparison.Ordinal);
            if (!choice.IsCash && parenIdx > 0)
            {
                cleanItemLabel = cleanItemLabel.Substring(0, parenIdx);
            }

            CloseMenu(suppressCombat: false);

            if (TryAdvanceQuestFromGift(target, player, choice))
            {
                return;
            }

            try
            {
                EvoVNatives.TaskStandStill(target.Handle, 6500);
                EvoVNatives.TaskTurnPedToFaceEntity(target.Handle, player.Handle, 6500);
            }
            catch
            {
                // Non-fatal
            }

            string eventPrompt = NpcAiChatEngine.BuildGiftEventPromptMessage(cleanItemLabel, choice.Amount, choice.IsCash);
            bool aiReady = _config != null && _config.EnableAiNpcChat &&
                NpcAiChatEngine.FormatProviderBadge(_config.EnableAiNpcChat, _config.AiProvider, _config.AiApiKey)
                    .StartsWith("AI:", StringComparison.OrdinalIgnoreCase);

            if (aiReady)
            {
                int roll = _rng.Next(0, 100);
                Task<NpcAiChatResult> task = _aiClient.SendChatAsync(_config, snapshot, historyCopy, eventPrompt, roll);
                _pendingAi = new PendingAiRequest
                {
                    TargetPed = target,
                    Snapshot = snapshot,
                    PlayerMessage = choice.IsCash ? $"Memberi ${choice.Amount}" : $"Memberi {cleanItemLabel}",
                    Task = task
                };
            }
            else
            {
                NpcInteractionOutcome offlineGift = NpcAiChatEngine.EvaluateOfflineGiftReaction(snapshot, cleanItemLabel, choice.Amount, choice.IsCash);
                AppendHistory(target.Handle, choice.IsCash ? $"Memberi ${choice.Amount}" : $"Memberi {cleanItemLabel}", offlineGift.ReplyText);
                ApplyOutcome(target, player, snapshot, offlineGift, isHostileCommand: false, usedLiveAi: false);
            }
        }


        private static char MapKeyToAscii(Keys key, bool shift)
        {
            if (key >= Keys.A && key <= Keys.Z)
            {
                char c = (char)('a' + (key - Keys.A));
                return shift ? char.ToUpperInvariant(c) : c;
            }

            if (key >= Keys.D0 && key <= Keys.D9)
            {
                int digit = key - Keys.D0;
                if (!shift)
                {
                    return (char)('0' + digit);
                }

                switch (digit)
                {
                    case 1: return '!';
                    case 4: return '$';
                    case 5: return '%';
                    case 7: return '&';
                    case 9: return '(';
                    case 0: return ')';
                    default: return '\0';
                }
            }

            if (key >= Keys.NumPad0 && key <= Keys.NumPad9)
            {
                return (char)('0' + (key - Keys.NumPad0));
            }

            switch (key)
            {
                case Keys.Space: return ' ';
                case Keys.Oemcomma: return ',';
                case Keys.OemPeriod: return '.';
                case Keys.OemQuestion: return shift ? '?' : '/';
                case Keys.OemMinus: return shift ? '_' : '-';
                case Keys.Oemplus: return shift ? '+' : '=';
                case Keys.OemQuotes: return shift ? '"' : '\'';
                case Keys.OemSemicolon: return shift ? ':' : ';';
                default: return '\0';
            }
        }
    }
}
