using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using EvoV.Core;
using EvoV.Diagnostics;
using EvoV.Persistence;
using GTA;
using GTA.Math;
using GTA.UI;
using LemonUI;
using LemonUI.Menus;
using Direction = LemonUI.Menus.Direction;

namespace EvoV.UI
{
    /// <summary>
    /// Central LemonUI Sandbox control menu (Sandbox toggle, character slots, world settings, and diagnostics).
    /// </summary>
    public sealed class EvoVMainMenu
    {
        private const string ComponentName = "EvoVMainMenu";

        private readonly ObjectPool _pool;
        private readonly EvoVConfig _config;
        private readonly ConfigStore _configStore;
        private readonly ProfileStore _profileStore;
        private readonly CharacterCreatorMenu _creatorMenu;
        private readonly TickScheduler _scheduler;
        private readonly StorySnapshot _storySnapshot;
        private readonly EvoVLogger _logger;

        private readonly Func<bool> _isSandboxActive;
        private readonly Func<CharacterProfile> _getActiveProfile;
        private readonly Action _onEnterSandbox;
        private readonly Action _onExitSandbox;
        private readonly Action<CharacterProfile, bool> _onActivateProfile;
        private readonly Action<CharacterProfile> _onOpenEditAppearance;
        private readonly Action _onBeforeNewCharacter;
        private readonly Action _onCancelNewCharacter;
        private readonly Action _onRequestNewCharacter;

        private readonly NativeMenu _charactersMenu;
        private readonly NativeMenu _switchProfileMenu;
        private readonly NativeMenu _deleteProfileMenu;
        private readonly NativeMenu _worldSettingsMenu;
        private readonly NativeMenu _debugMenu;

        private readonly NativeItem _sandboxToggleItem;
        private readonly NativeItem _editAppearanceItem;

        private readonly NativeDynamicItem<DensityStep> _pedDensityItem;
        private readonly NativeDynamicItem<DensityStep> _vehicleDensityItem;
        private readonly NativeCheckboxItem _wantedCheckboxItem;

        private readonly NativeCheckboxItem _debugLogCheckboxItem;
        private readonly NativeCheckboxItem _debugOverlayCheckboxItem;

        private bool _suppressEvents;
        private bool _suppressMenuReopenOnDismiss;
        private string _pendingDeleteProfileId;

        public EvoVMainMenu(
            ObjectPool pool,
            EvoVConfig config,
            ConfigStore configStore,
            ProfileStore profileStore,
            CharacterCreatorMenu creatorMenu,
            TickScheduler scheduler,
            StorySnapshot storySnapshot,
            EvoVLogger logger = null,
            Func<bool> isSandboxActive = null,
            Func<CharacterProfile> getActiveProfile = null,
            Action onEnterSandbox = null,
            Action onExitSandbox = null,
            Action<CharacterProfile, bool> onActivateProfile = null,
            Action<CharacterProfile> onOpenEditAppearance = null,
            Action onBeforeNewCharacter = null,
            Action onCancelNewCharacter = null,
            Action onRequestNewCharacter = null)
        {
            _pool = pool ?? throw new ArgumentNullException(nameof(pool));
            _config = config ?? throw new ArgumentNullException(nameof(config));
            _configStore = configStore ?? throw new ArgumentNullException(nameof(configStore));
            _profileStore = profileStore ?? throw new ArgumentNullException(nameof(profileStore));
            _creatorMenu = creatorMenu ?? throw new ArgumentNullException(nameof(creatorMenu));
            _scheduler = scheduler;
            _storySnapshot = storySnapshot;
            _logger = logger;

            _isSandboxActive = isSandboxActive;
            _getActiveProfile = getActiveProfile;
            _onEnterSandbox = onEnterSandbox;
            _onExitSandbox = onExitSandbox;
            _onActivateProfile = onActivateProfile;
            _onOpenEditAppearance = onOpenEditAppearance;
            _onBeforeNewCharacter = onBeforeNewCharacter;
            _onCancelNewCharacter = onCancelNewCharacter;
            _onRequestNewCharacter = onRequestNewCharacter;

            RootMenu = new NativeMenu("EVOV", "SANDBOX MENU", "Single-Player Hardcore Survival Sandbox.");
            _charactersMenu = new NativeMenu("EVOV", "CHARACTERS", "Create, switch, or delete Sandbox character profiles.");
            _switchProfileMenu = new NativeMenu("EVOV", "SWITCH PROFILE", "Load a saved Sandbox character profile.");
            _deleteProfileMenu = new NativeMenu("EVOV", "DELETE PROFILE", "Permanently delete an inactive character profile.");
            _worldSettingsMenu = new NativeMenu("EVOV", "WORLD SETTINGS", "Traffic, pedestrian density, and police wanted settings.");
            _debugMenu = new NativeMenu("EVOV", "DEBUG & DIAGNOSTICS", "Debug logging, telemetry overlay, and log snapshots.");

            _sandboxToggleItem = new NativeItem("Enter Sandbox Mode", "Switch into isolated Hardcore Sandbox freemode.");
            _sandboxToggleItem.Activated += OnSandboxToggleActivated;

            _editAppearanceItem = new NativeItem("Edit Current Character Appearance", "Customize the active Sandbox character's appearance.");
            _editAppearanceItem.Activated += OnEditAppearanceActivated;

            // Characters submenu
            var newCharItem = new NativeItem("New Character", "Create a new Hardcore Sandbox character ($0, unarmed).");
            newCharItem.Activated += OnNewCharacterActivated;

            _charactersMenu.Add(newCharItem);
            _charactersMenu.AddSubMenu(_switchProfileMenu);
            _charactersMenu.AddSubMenu(_deleteProfileMenu);

            _switchProfileMenu.Shown += (_, _) => PopulateSwitchProfileMenu();
            _deleteProfileMenu.Shown += (_, _) =>
            {
                _pendingDeleteProfileId = null;
                PopulateDeleteProfileMenu();
            };
            _deleteProfileMenu.SelectedIndexChanged += (_, _) => ResetPendingDeleteConfirmation();

            // World Settings submenu
            _pedDensityItem = new NativeDynamicItem<DensityStep>(
                "Ped Density",
                "Ambient and scenario pedestrian density multiplier (0.0 - 1.0).",
                DensityStep.FromFloat(_config.PedDensity));
            _pedDensityItem.ItemChanged += (_, e) =>
            {
                DensityStep next = e.Object.Step(e.Direction);
                e.Object = next;
                _config.PedDensity = next.Value;
                SaveConfigSafely();
            };

            _vehicleDensityItem = new NativeDynamicItem<DensityStep>(
                "Vehicle Density",
                "Traffic and parked vehicle density multiplier (0.0 - 1.0).",
                DensityStep.FromFloat(_config.VehicleDensity));
            _vehicleDensityItem.ItemChanged += (_, e) =>
            {
                DensityStep next = e.Object.Step(e.Direction);
                e.Object = next;
                _config.VehicleDensity = next.Value;
                SaveConfigSafely();
            };

            _wantedCheckboxItem = new NativeCheckboxItem(
                "Police / Wanted",
                "Allow police dispatch and wanted levels in Sandbox mode.",
                _config.EnableWanted);
            _wantedCheckboxItem.CheckboxChanged += (_, _) =>
            {
                if (_suppressEvents)
                {
                    return;
                }

                _config.EnableWanted = _wantedCheckboxItem.Checked;
                SaveConfigSafely();
            };

            _worldSettingsMenu.Add(_pedDensityItem);
            _worldSettingsMenu.Add(_vehicleDensityItem);
            _worldSettingsMenu.Add(_wantedCheckboxItem);
            _worldSettingsMenu.Shown += (_, _) => SyncWorldSettingsFromConfig();

            // Debug & Diagnostics submenu
            _debugLogCheckboxItem = new NativeCheckboxItem(
                "Verbose Debug Logging",
                "Write verbose debug diagnostics to evov.log.",
                _config.EnableDebugLog);
            _debugLogCheckboxItem.CheckboxChanged += (_, _) =>
            {
                if (_suppressEvents)
                {
                    return;
                }

                _config.EnableDebugLog = _debugLogCheckboxItem.Checked;
                SaveConfigSafely();
            };

            _debugOverlayCheckboxItem = new NativeCheckboxItem(
                "Debug HUD Overlay",
                "Show compact telemetry and recent Warn/Error log entries on screen.",
                _config.ShowDebugOverlay);
            _debugOverlayCheckboxItem.CheckboxChanged += (_, _) =>
            {
                if (_suppressEvents)
                {
                    return;
                }

                _config.ShowDebugOverlay = _debugOverlayCheckboxItem.Checked;
                SaveConfigSafely();
            };

            var dumpSnapshotItem = new NativeItem(
                "Dump State Snapshot to Log",
                "Write scheduler diagnostics, StorySnapshot, config, and ped state to evov.log.");
            dumpSnapshotItem.Activated += (_, _) => DumpStateSnapshotToLog();

            _debugMenu.Add(_debugLogCheckboxItem);
            _debugMenu.Add(_debugOverlayCheckboxItem);
            _debugMenu.Add(dumpSnapshotItem);
            _debugMenu.Shown += (_, _) => SyncDebugSettingsFromConfig();

            // Root menu assembly (no manual save button; auto-save only per Hardcore Survival spec)
            RootMenu.Add(_sandboxToggleItem);
            RootMenu.AddSubMenu(_charactersMenu);
            RootMenu.Add(_editAppearanceItem);
            RootMenu.AddSubMenu(_worldSettingsMenu);
            RootMenu.AddSubMenu(_debugMenu);
            RootMenu.Shown += (_, _) => RefreshState();

            // Register all menus and submenus in the single shared ObjectPool once.
            _pool.Add(RootMenu);
            _pool.Add(_charactersMenu);
            _pool.Add(_switchProfileMenu);
            _pool.Add(_deleteProfileMenu);
            _pool.Add(_worldSettingsMenu);
            _pool.Add(_debugMenu);

            RefreshState();
        }

        public NativeMenu RootMenu { get; }

        public bool IsMenuReopenSuppressed => _suppressMenuReopenOnDismiss;

        public void ToggleVisible()
        {
            if (_creatorMenu.IsOpen)
            {
                _suppressMenuReopenOnDismiss = true;
                try
                {
                    _creatorMenu.Dismiss();
                    _pool.HideAll();
                }
                finally
                {
                    _suppressMenuReopenOnDismiss = false;
                }

                return;
            }

            if (_pool.AreAnyVisible)
            {
                _pool.HideAll();
                return;
            }

            RefreshState();
            RootMenu.Visible = true;
        }

        public void RefreshState()
        {
            bool sandboxActive = IsSandboxActive();
            CharacterProfile activeProfile = GetActiveProfile();

            if (sandboxActive)
            {
                _sandboxToggleItem.Title = "Exit Sandbox Mode";
                _sandboxToggleItem.AltTitle = "[ACTIVE]";
                _sandboxToggleItem.Description = activeProfile != null
                    ? $"Save '{activeProfile.Name}' and return to Story Mode."
                    : "Return to Story Mode.";
            }
            else
            {
                _sandboxToggleItem.Title = "Enter Sandbox Mode";
                _sandboxToggleItem.AltTitle = "[OFF]";
                _sandboxToggleItem.Description = "Switch into isolated Hardcore Sandbox freemode.";
            }

            bool canEditAppearance = sandboxActive && activeProfile != null;
            _editAppearanceItem.Enabled = canEditAppearance;
            _editAppearanceItem.Description = canEditAppearance
                ? $"Customize {activeProfile.Name}'s face, hair, overlays, and clothing."
                : "Enter Sandbox Mode with an active character first.";

            SyncWorldSettingsFromConfig();
            SyncDebugSettingsFromConfig();
        }

        private void OnSandboxToggleActivated(object sender, EventArgs e)
        {
            bool sandboxActive = IsSandboxActive();
            _pool.HideAll();

            if (sandboxActive)
            {
                _onExitSandbox?.Invoke();
            }
            else
            {
                _onEnterSandbox?.Invoke();
            }
        }

        private void OnNewCharacterActivated(object sender, EventArgs e)
        {
            _pool.HideAll();

            if (_onRequestNewCharacter != null)
            {
                _onRequestNewCharacter();
                return;
            }

            BeginNewCharacterCreator();
        }

        public void BeginNewCharacterCreator()
        {
            _onBeforeNewCharacter?.Invoke();

            _creatorMenu.OpenForNewProfile(
                (newProfile, _) =>
                {
                    _config.LastActiveProfileId = newProfile.Id;
                    SaveConfigSafely();
                    _onActivateProfile?.Invoke(newProfile, true);
                },
                () =>
                {
                    _onCancelNewCharacter?.Invoke();
                    if (!_suppressMenuReopenOnDismiss)
                    {
                        RefreshState();
                        _charactersMenu.Visible = true;
                    }
                });
        }

        private void OnEditAppearanceActivated(object sender, EventArgs e)
        {
            CharacterProfile active = GetActiveProfile();
            if (!IsSandboxActive() || active == null)
            {
                Notification.PostTicker("~y~EvoV: Enter Sandbox Mode with a character first.", false);
                return;
            }

            _pool.HideAll();

            if (_onOpenEditAppearance != null)
            {
                _onOpenEditAppearance(active);
                return;
            }

            _creatorMenu.OpenForEdit(
                active,
                _ => Notification.PostTicker("~g~EvoV: Character appearance updated.", false),
                () =>
                {
                    if (!_suppressMenuReopenOnDismiss)
                    {
                        RefreshState();
                        RootMenu.Visible = true;
                    }
                });
        }

        private void PopulateSwitchProfileMenu()
        {
            _switchProfileMenu.Clear();
            IReadOnlyList<CharacterProfile> profiles = _profileStore.ListProfiles();

            if (profiles.Count == 0)
            {
                _switchProfileMenu.Add(new NativeItem("No Saved Profiles", "Create a new character first.") { Enabled = false });
                return;
            }

            CharacterProfile active = GetActiveProfile();
            bool sandboxActive = IsSandboxActive();

            for (int i = 0; i < profiles.Count; i++)
            {
                CharacterProfile profile = profiles[i];
                bool isActive = sandboxActive && active != null && string.Equals(active.Id, profile.Id, StringComparison.OrdinalIgnoreCase);

                CharacterProfile displayProfile = isActive ? active : profile;
                string cash = HudFormatter.FormatCash(displayProfile.Cash);
                string altTitle = isActive ? $"{cash} [ACTIVE]" : cash;
                string desc = isActive
                    ? $"Currently active character. {displayProfile.Gender} | HP {displayProfile.Health} | Armor {displayProfile.Armor} | Deaths {displayProfile.Stats?.Deaths ?? 0}"
                    : $"{displayProfile.Gender} | HP {displayProfile.Health} | Armor {displayProfile.Armor} | Deaths {displayProfile.Stats?.Deaths ?? 0}";

                var item = new NativeItem(displayProfile.Name, desc, altTitle)
                {
                    Enabled = !isActive
                };
                if (!isActive)
                {
                    item.Activated += (_, _) =>
                    {
                        _config.LastActiveProfileId = profile.Id;
                        SaveConfigSafely();
                        _pool.HideAll();
                        _onActivateProfile?.Invoke(profile, false);
                    };
                }

                _switchProfileMenu.Add(item);
            }
        }

        private void PopulateDeleteProfileMenu()
        {
            _deleteProfileMenu.Clear();
            IReadOnlyList<CharacterProfile> profiles = _profileStore.ListProfiles();

            if (profiles.Count == 0)
            {
                _deleteProfileMenu.Add(new NativeItem("No Saved Profiles", "There are no profiles to delete.") { Enabled = false });
                return;
            }

            CharacterProfile active = GetActiveProfile();
            bool sandboxActive = IsSandboxActive();

            for (int i = 0; i < profiles.Count; i++)
            {
                CharacterProfile profile = profiles[i];
                bool isActiveInSandbox = sandboxActive && active != null && string.Equals(active.Id, profile.Id, StringComparison.OrdinalIgnoreCase);

                string cash = HudFormatter.FormatCash(profile.Cash);
                var item = new NativeItem(
                    profile.Name,
                    isActiveInSandbox
                        ? "Cannot delete the active Sandbox character. Exit Sandbox or switch profiles first."
                        : $"Select twice to permanently delete '{profile.Name}' ({cash}).",
                    isActiveInSandbox ? "[ACTIVE]" : cash)
                {
                    Enabled = !isActiveInSandbox,
                    Tag = profile
                };

                item.Activated += (_, _) => HandleDeleteProfileClick(item, profile);
                _deleteProfileMenu.Add(item);
            }
        }

        private void HandleDeleteProfileClick(NativeItem item, CharacterProfile profile)
        {
            if (IsSandboxActive())
            {
                CharacterProfile active = GetActiveProfile();
                if (active != null && string.Equals(active.Id, profile.Id, StringComparison.OrdinalIgnoreCase))
                {
                    Notification.PostTicker("~y~EvoV: Exit Sandbox or switch profiles before deleting the active character.", false);
                    return;
                }
            }

            if (!string.Equals(_pendingDeleteProfileId, profile.Id, StringComparison.OrdinalIgnoreCase))
            {
                ResetPendingDeleteConfirmation();
                _pendingDeleteProfileId = profile.Id;
                item.AltTitle = "[CONFIRM DELETE]";
                item.Description = $"Press Select again to permanently delete '{profile.Name}'.";
                return;
            }

            _pendingDeleteProfileId = null;

            try
            {
                bool deleted = _profileStore.DeleteProfile(profile.Id);
                if (deleted)
                {
                    if (string.Equals(_config.LastActiveProfileId, profile.Id, StringComparison.OrdinalIgnoreCase))
                    {
                        _config.LastActiveProfileId = string.Empty;
                        SaveConfigSafely();
                    }

                    _logger?.Info(ComponentName, $"Deleted character profile '{profile.Id}' ({profile.Name}).");
                    Notification.PostTicker($"~y~EvoV: Deleted character '{profile.Name}'.", false);
                }
            }
            catch (Exception ex)
            {
                _logger?.Error(ComponentName, $"Failed to delete profile '{profile.Id}'.", ex);
                Notification.PostTicker("~r~EvoV: Failed to delete profile.", true);
            }

            PopulateDeleteProfileMenu();
        }

        private void ResetPendingDeleteConfirmation()
        {
            if (string.IsNullOrEmpty(_pendingDeleteProfileId))
            {
                return;
            }

            string pendingId = _pendingDeleteProfileId;
            _pendingDeleteProfileId = null;
            for (int i = 0; i < _deleteProfileMenu.Items.Count; i++)
            {
                NativeItem item = _deleteProfileMenu.Items[i];
                if (!item.Enabled)
                {
                    continue;
                }

                if (item.Tag is CharacterProfile profile &&
                    string.Equals(profile.Id, pendingId, StringComparison.OrdinalIgnoreCase))
                {
                    item.AltTitle = HudFormatter.FormatCash(profile.Cash);
                    item.Description = $"Select twice to permanently delete '{profile.Name}' ({item.AltTitle}).";
                }
            }
        }

        private void SyncWorldSettingsFromConfig()
        {
            _pedDensityItem.SelectedItem = DensityStep.FromFloat(_config.PedDensity);
            _vehicleDensityItem.SelectedItem = DensityStep.FromFloat(_config.VehicleDensity);

            _suppressEvents = true;
            try
            {
                _wantedCheckboxItem.Checked = _config.EnableWanted;
            }
            finally
            {
                _suppressEvents = false;
            }
        }

        private void SyncDebugSettingsFromConfig()
        {
            _suppressEvents = true;
            try
            {
                _debugLogCheckboxItem.Checked = _config.EnableDebugLog;
                _debugOverlayCheckboxItem.Checked = _config.ShowDebugOverlay;
            }
            finally
            {
                _suppressEvents = false;
            }
        }

        private void SaveConfigSafely()
        {
            try
            {
                _configStore.Save(_config);
            }
            catch (Exception ex)
            {
                _logger?.Error(ComponentName, "Failed to persist config.json.", ex);
            }
        }

        private void DumpStateSnapshotToLog()
        {
            if (_logger == null)
            {
                return;
            }

            try
            {
                var sb = new StringBuilder(512);
                sb.AppendLine("=== EvoV State Snapshot ===");
                sb.AppendLine(_logger.FormatDiagnosticsHeader());

                bool sandboxActive = IsSandboxActive();
                CharacterProfile profile = GetActiveProfile();
                sb.AppendLine(string.Format(
                    CultureInfo.InvariantCulture,
                    "SandboxActive={0} | ActiveProfile={1}",
                    sandboxActive,
                    profile != null
                        ? $"{profile.Id} ('{profile.Name}', {profile.Gender}, Cash={profile.Cash}, HP={profile.Health}, Armor={profile.Armor}, Weapons={profile.Weapons?.Count ?? 0})"
                        : "(none)"));

                sb.AppendLine(string.Format(
                    CultureInfo.InvariantCulture,
                    "Config: PedDensity={0:F2}, VehicleDensity={1:F2}, EnableWanted={2}, EnableDebugLog={3}, ShowDebugOverlay={4}, AutoSaveSec={5}, LastProfile={6}",
                    _config.PedDensity,
                    _config.VehicleDensity,
                    _config.EnableWanted,
                    _config.EnableDebugLog,
                    _config.ShowDebugOverlay,
                    _config.AutoSaveIntervalSeconds,
                    _config.LastActiveProfileId));

                if (_storySnapshot != null)
                {
                    sb.AppendLine(string.Format(
                        CultureInfo.InvariantCulture,
                        "StorySnapshot: Captured={0}, Model=0x{1:X8}, Pos=({2:F2}, {3:F2}, {4:F2}), Heading={5:F1}, HP={6}, Armor={7}",
                        _storySnapshot.IsCaptured,
                        unchecked((uint)_storySnapshot.ModelHash),
                        _storySnapshot.X,
                        _storySnapshot.Y,
                        _storySnapshot.Z,
                        _storySnapshot.Heading,
                        _storySnapshot.Health,
                        _storySnapshot.Armor));
                }

                Ped ped = Game.Player?.Character;
                if (ped != null && ped.Exists())
                {
                    Vector3 pos = ped.Position;
                    sb.AppendLine(string.Format(
                        CultureInfo.InvariantCulture,
                        "PlayerPed: Handle={0}, Model=0x{1:X8}, Pos=({2:F2}, {3:F2}, {4:F2}), Heading={5:F1}, HP={6}/{7}, Armor={8}, IsDead={9}",
                        ped.Handle,
                        unchecked((uint)ped.Model.Hash),
                        pos.X,
                        pos.Y,
                        pos.Z,
                        ped.Heading,
                        ped.Health,
                        ped.MaxHealth,
                        ped.Armor,
                        ped.IsDead));
                }
                else
                {
                    sb.AppendLine("PlayerPed: (unavailable)");
                }

                if (_scheduler != null)
                {
                    IReadOnlyList<ModuleDiagnostics> diagnostics = _scheduler.GetDiagnostics();
                    sb.AppendLine($"Modules ({diagnostics.Count}):");
                    for (int i = 0; i < diagnostics.Count; i++)
                    {
                        ModuleDiagnostics d = diagnostics[i];
                        sb.AppendLine(string.Format(
                            CultureInfo.InvariantCulture,
                            "  - {0}: Errors={1}, LastDurationMs={2}, LastError={3}",
                            d.Name,
                            d.ErrorCount,
                            d.LastDurationMs,
                            string.IsNullOrEmpty(d.LastError) ? "(none)" : d.LastError));
                    }
                }

                _logger.Info(ComponentName, sb.ToString().TrimEnd());
                Notification.PostTicker("~g~EvoV: State snapshot written to evov.log.", false);
            }
            catch (Exception ex)
            {
                _logger.Error(ComponentName, "Failed to dump diagnostics state snapshot.", ex);
            }
        }

        private bool IsSandboxActive()
        {
            return _isSandboxActive != null && _isSandboxActive();
        }

        private CharacterProfile GetActiveProfile()
        {
            return _getActiveProfile != null ? _getActiveProfile() : null;
        }

        private readonly struct DensityStep
        {
            private const int MaxStep = 10;

            public DensityStep(int stepIndex)
            {
                StepIndex = stepIndex < 0 ? 0 : (stepIndex > MaxStep ? MaxStep : stepIndex);
            }

            public int StepIndex { get; }

            public float Value => StepIndex / 10.0f;

            public DensityStep Step(Direction direction)
            {
                int delta = direction == Direction.Left ? -1 : 1;
                return new DensityStep(StepIndex + delta);
            }

            public static DensityStep FromFloat(float value)
            {
                float clamped = float.IsNaN(value) || float.IsInfinity(value) ? 0.7f : Math.Max(0f, Math.Min(1f, value));
                int index = (int)Math.Round(clamped * MaxStep, MidpointRounding.AwayFromZero);
                return new DensityStep(index);
            }

            public override string ToString() => Value.ToString("0.0", CultureInfo.InvariantCulture);
        }
    }
}
