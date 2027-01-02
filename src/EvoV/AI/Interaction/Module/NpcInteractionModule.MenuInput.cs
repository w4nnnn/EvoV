using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using System.Windows.Forms;
using EvoV.Core;
using EvoV.Diagnostics;
using EvoV.GameBridge;
using EvoV.Inventory;
using EvoV.Overlay;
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

        private const int DealGridColumns = 4;
        private const int GiveCashGridColumns = 2;

        private static int NavigateDualWingGrid(
            int currentIndex,
            int leftCount,
            int totalCount,
            int leftCols,
            int rightCols,
            Keys key)
        {
            if (totalCount <= 0)
            {
                return 0;
            }

            if (currentIndex < 0 || currentIndex >= totalCount)
            {
                return 0;
            }

            int rightCount = Math.Max(0, totalCount - leftCount);
            bool inLeft = leftCount > 0 && currentIndex < leftCount;

            if (key == Keys.Q)
            {
                return leftCount > 0 ? (inLeft ? currentIndex : 0) : currentIndex;
            }

            if (key == Keys.E)
            {
                return rightCount > 0 ? (!inLeft ? currentIndex : leftCount) : currentIndex;
            }

            if (key == Keys.Tab)
            {
                if (inLeft && rightCount > 0) return leftCount;
                if (!inLeft && leftCount > 0) return 0;
                return currentIndex;
            }

            int local = inLeft ? currentIndex : currentIndex - leftCount;
            int wCount = inLeft ? leftCount : rightCount;
            int cols = Math.Max(1, inLeft ? leftCols : rightCols);
            int row = local / cols;
            int col = local % cols;
            int wingOffset = inLeft ? 0 : leftCount;

            switch (key)
            {
                case Keys.Left:
                    if (col > 0)
                    {
                        return wingOffset + local - 1;
                    }

                    if (!inLeft && leftCount > 0)
                    {
                        int targetRow = Math.Min(row, (leftCount - 1) / Math.Max(1, leftCols));
                        int targetLocal = Math.Min(leftCount - 1, targetRow * leftCols + (leftCols - 1));
                        return targetLocal;
                    }

                    return wingOffset + ((local - 1 + wCount) % wCount);

                case Keys.Right:
                    if (col < cols - 1 && local + 1 < wCount)
                    {
                        return wingOffset + local + 1;
                    }

                    if (inLeft && rightCount > 0)
                    {
                        int targetRow = Math.Min(row, (rightCount - 1) / Math.Max(1, rightCols));
                        int targetLocal = Math.Min(rightCount - 1, targetRow * rightCols);
                        return leftCount + targetLocal;
                    }

                    return wingOffset + ((local + 1) % wCount);

                case Keys.Up:
                    if (local - cols >= 0)
                    {
                        return wingOffset + local - cols;
                    }

                    int lastRow = (wCount - 1) / cols;
                    int wrapUp = Math.Min(wCount - 1, lastRow * cols + col);
                    return wingOffset + wrapUp;

                case Keys.Down:
                    if (local + cols < wCount)
                    {
                        return wingOffset + local + cols;
                    }

                    int wrapDown = Math.Min(wCount - 1, col);
                    return wingOffset + wrapDown;

                default:
                    return currentIndex;
            }
        }

        private int CountGiveCashChoices()
        {
            int count = 0;
            for (int i = 0; i < _giveChoices.Count; i++)
            {
                if (_giveChoices[i].IsCash) count++;
            }

            return count;
        }

        private bool HandleGivePickerKeyDown(Keys key)
        {
            switch (key)
            {
                case Keys.Up:
                case Keys.Down:
                case Keys.Left:
                case Keys.Right:
                case Keys.Q:
                case Keys.E:
                case Keys.Tab:
                    _giveSelectedIndex = NavigateDualWingGrid(
                        _giveSelectedIndex,
                        CountGiveCashChoices(),
                        _giveChoices.Count,
                        GiveCashGridColumns,
                        DealGridColumns,
                        key);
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

                case Keys.D7:
                case Keys.NumPad7:
                    return TryExecuteGiveSlot(6);

                case Keys.D8:
                case Keys.NumPad8:
                    return TryExecuteGiveSlot(7);

                case Keys.D9:
                case Keys.NumPad9:
                    return TryExecuteGiveSlot(8);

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

            char ch = KeyboardInputMapper.MapKeyToAscii(key, shift);
            if (ch != '\0' && _chatBuffer.Length < MaxChatInputLength)
            {
                _chatBuffer += ch;
            }

            // Swallow all keys while typing so gameplay hotkeys never trigger mid-sentence.
            return true;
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

    }
}
