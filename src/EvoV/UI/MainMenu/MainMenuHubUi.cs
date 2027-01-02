using System;
using System.Collections.Generic;
using System.Drawing;
using EvoV.Core;
using EvoV.GameBridge;
using EvoV.Inventory;
using EvoV.UI.Kit;
using GTA;

namespace EvoV.UI
{
    internal enum HubTab
    {
        Characters = 0,
        World = 1,
        Debug = 2
    }

    internal enum SettingsCategory
    {
        General = 0,
        WorldAi = 1,
        Mechanics = 2,
        DataDiagnostics = 3,
        DevInventory = 4
    }

    /// <summary>
    /// F7 Sandbox Hub lifecycle host backed by MainMenuOverlay (React).
    /// </summary>
    internal sealed partial class MainMenuHubUi
    {
        private readonly EvoVMainMenu _host;
        private readonly EvoVUiCanvas _ui = new EvoVUiCanvas();
        private readonly List<CachedProfileCard> _allProfiles = new List<CachedProfileCard>(16);

        private bool _isOpen;
        private bool _radarHiddenByHub;
        private bool _waitAcceptRelease;
        private bool _sandboxActive;
        private string _statusToast = string.Empty;
        private int _statusToastUntilMs;

        public MainMenuHubUi(EvoVMainMenu host)
        {
            _host = host ?? throw new ArgumentNullException(nameof(host));
        }

        public bool IsOpen => _isOpen;

        public void Open(HubTab initialTab = HubTab.Characters)
        {
            _statusToast = string.Empty;
            _statusToastUntilMs = 0;
            _waitAcceptRelease = true;
            _ui.ResetInputState();
            _overlaySession.ResetCache();
            RefreshProfiles();
            _isOpen = true;
            EvoVNatives.DisplayRadar(false);
            _radarHiddenByHub = true;
        }

        public void Close()
        {
            _isOpen = false;
            _overlaySession.ApplyGameState(false);
            _overlaySession.NotifyClosedIfNeeded(_host.OverlayBridge, EvoV.Overlay.OverlayMainMenuSnapshot.ClosedJson(_host.IsSandboxActive));
            if (_radarHiddenByHub)
            {
                EvoVNatives.DisplayRadar(true);
                _radarHiddenByHub = false;
            }
            _ui.ResetInputState();
        }

        public void HandleEscape()
        {
            if (!_isOpen)
            {
                return;
            }

            Close();
        }

        public void RefreshProfiles()
        {
            _allProfiles.Clear();

            IReadOnlyList<CharacterProfile> profiles = _host.ListProfiles();
            CharacterProfile active = _host.ActiveProfile;
            _sandboxActive = _host.IsSandboxActive;
            string lastId = _host.LastActiveProfileId;

            if (profiles != null)
            {
                for (int i = 0; i < profiles.Count; i++)
                {
                    CharacterProfile raw = profiles[i];
                    if (raw == null)
                    {
                        continue;
                    }

                    bool isActiveInSandbox = _sandboxActive &&
                        active != null &&
                        string.Equals(active.Id, raw.Id, StringComparison.OrdinalIgnoreCase);

                    CharacterProfile display = isActiveInSandbox ? active : raw;
                    bool isLastPlayed = !isActiveInSandbox &&
                        !_sandboxActive &&
                        !string.IsNullOrEmpty(lastId) &&
                        string.Equals(lastId, display.Id, StringComparison.OrdinalIgnoreCase);

                    string displayName = string.IsNullOrWhiteSpace(display.Name)
                        ? "Unnamed"
                        : display.Name.Trim();

                    _allProfiles.Add(new CachedProfileCard(
                        display,
                        displayName,
                        InventoryPalette.Cash(display.Cash),
                        InventoryPalette.Cash(display.BankBalance),
                        MainMenuHubMath.FormatProfileMetaLine(display),
                        isActiveInSandbox,
                        isLastPlayed));
                }
            }
        }

        public void UpdateAndDraw()
        {
            if (!_isOpen)
            {
                return;
            }

            TryUpdateReactOverlay();
        }

        private void ShowToast(string message, Color color)
        {
            _statusToast = message ?? string.Empty;
            _statusToastUntilMs = Game.GameTime + 2400;
        }

        private void RunDevAction(Func<bool> action, string successToast, string failToast = "GAGAL")
        {
            if (!_host.IsSandboxActive)
            {
                ShowToast("MASUK SANDBOX DULU", UiColors.Warning);
                return;
            }

            if (action != null && action())
            {
                ShowToast(successToast, UiColors.Success);
            }
            else
            {
                ShowToast(failToast, UiColors.Warning);
            }
        }

        private readonly struct CachedProfileCard
        {
            public CachedProfileCard(
                CharacterProfile profile,
                string name,
                string cashText,
                string bankText,
                string metaText,
                bool isActiveInSandbox,
                bool isLastPlayed)
            {
                Profile = profile;
                Name = name;
                CashText = cashText;
                BankText = bankText;
                MetaText = metaText;
                IsActiveInSandbox = isActiveInSandbox;
                IsLastPlayed = isLastPlayed;
            }

            public CharacterProfile Profile { get; }
            public string Name { get; }
            public string CashText { get; }
            public string BankText { get; }
            public string MetaText { get; }
            public bool IsActiveInSandbox { get; }
            public bool IsLastPlayed { get; }
        }
    }
}
