using System;
using System.Collections.Generic;
using EvoV.Core;
using EvoV.Diagnostics;
using EvoV.GameBridge;
using EvoV.Persistence;
using GTA;
using GTA.Math;

namespace EvoV.Survival
{
    /// <summary>
    /// Synchronizes active ped loadout, vitals, and world position with the persistent profile and drives periodic auto-saves.
    /// </summary>
    public sealed class SurvivalStateService : IEvoVModule
    {
        private const string ComponentName = "SurvivalState";
        private const int PollIntervalMs = 250;
        private const int MinimumAliveHealth = 100;
        private const int DefaultMaxHealth = 200;
        private const long MaxPlayTimeDeltaMs = 5000L;

        private static readonly uint ObjectWeaponHash = StringHash.AtStringHashUtf8("OBJECT");

        private readonly ProfileStore _profileStore;
        private readonly EvoVConfig _config;
        private readonly WalletIsolationService _walletService;
        private readonly EvoVLogger _logger;

        private CharacterProfile _activeProfile;
        private bool _hasAutoSaveBaseline;
        private long _lastAutoSaveMs;
        private bool _resetAutoSaveBaseline;
        private bool _hasPlayTimeBaseline;
        private long _lastPlayTimeTickMs;
        private long _pendingPlayTimeMs;

        public SurvivalStateService(
            ProfileStore profileStore,
            EvoVConfig config,
            EvoVLogger logger = null,
            WalletIsolationService walletService = null)
        {
            _profileStore = profileStore ?? throw new ArgumentNullException(nameof(profileStore));
            _config = config ?? throw new ArgumentNullException(nameof(config));
            _logger = logger;
            _walletService = walletService;
        }

        public string Name => ComponentName;

        public int IntervalMs => PollIntervalMs;

        public CharacterProfile ActiveProfile => _activeProfile;

        public void BindProfile(CharacterProfile profile)
        {
            _activeProfile = profile;
            ResetTimers();
        }

        public void OnSandboxEnter()
        {
            ResetTimers();
            _logger?.Debug(ComponentName, "Survival state tracking active.");
        }

        public void OnSandboxExit()
        {
            ResetTimers();
            _logger?.Debug(ComponentName, "Survival state tracking paused.");
        }

        public void Update(long nowMs)
        {
            if (_activeProfile == null)
            {
                return;
            }

            _walletService?.SyncObservedCashDelta(_activeProfile);
            AccumulatePlayTime(nowMs);

            if (!_hasAutoSaveBaseline || _resetAutoSaveBaseline || nowMs < _lastAutoSaveMs)
            {
                _hasAutoSaveBaseline = true;
                _resetAutoSaveBaseline = false;
                _lastAutoSaveMs = nowMs;
                return;
            }

            int intervalSeconds = _config.AutoSaveIntervalSeconds;
            if (intervalSeconds <= 0)
            {
                return;
            }

            long intervalMs = (long)intervalSeconds * 1000L;
            if (nowMs - _lastAutoSaveMs >= intervalMs)
            {
                _lastAutoSaveMs = nowMs;
                ForceAutoSave("periodic");
            }
        }

        /// <summary>
        /// Reads live position, heading, vitals, and weapons from the local player ped into the bound profile.
        /// </summary>
        public void SyncFromPed()
        {
            if (_activeProfile == null)
            {
                return;
            }

            Ped ped = Game.Player?.Character;
            if (!IsPedValidAndAlive(ped))
            {
                return;
            }

            try
            {
                Vector3 position = ped.Position;
                _activeProfile.SpawnX = position.X;
                _activeProfile.SpawnY = position.Y;
                _activeProfile.SpawnZ = position.Z;
                _activeProfile.SpawnHeading = ped.Heading;

                int health = ped.Health;
                _activeProfile.Health = health < MinimumAliveHealth ? MinimumAliveHealth : health;
                _activeProfile.Armor = Math.Max(0, ped.Armor);

                SyncWeaponsFromPed(ped, _activeProfile);
            }
            catch (Exception ex)
            {
                _logger?.Error(ComponentName, "SyncFromPed failed.", ex);
            }
        }

        /// <summary>
        /// Replaces the local player ped's weapons, health, and armor with the state stored on the bound profile.
        /// </summary>
        public void ApplyLoadoutToPed()
        {
            if (_activeProfile == null)
            {
                return;
            }

            Ped ped = Game.Player?.Character;
            if (ped == null || !ped.Exists())
            {
                return;
            }

            try
            {
                ped.Weapons.RemoveAll();

                List<WeaponLoadoutEntry> weapons = _activeProfile.Weapons;
                if (weapons != null && weapons.Count > 0)
                {
                    for (int i = 0; i < weapons.Count; i++)
                    {
                        GiveWeaponEntryToPed(ped, weapons[i]);
                    }
                }
                else
                {
                    ped.Weapons.Select(WeaponHash.Unarmed, true);
                }

                if (IsPedValidAndAlive(ped))
                {
                    int maxHealth = Math.Max(DefaultMaxHealth, ped.MaxHealth);
                    if (ped.MaxHealth < maxHealth)
                    {
                        ped.MaxHealth = maxHealth;
                    }

                    int targetHealth = _activeProfile.Health;
                    if (targetHealth < MinimumAliveHealth)
                    {
                        targetHealth = MinimumAliveHealth;
                    }
                    else if (targetHealth > maxHealth)
                    {
                        targetHealth = maxHealth;
                    }

                    EvoVNatives.SetEntityHealth(ped.Handle, targetHealth);
                }

                int maxArmor = Math.Max(0, Game.Player.MaxArmor);
                int targetArmor = _activeProfile.Armor < 0 ? 0 : _activeProfile.Armor;
                if (maxArmor > 0 && targetArmor > maxArmor)
                {
                    targetArmor = maxArmor;
                }

                ped.Armor = targetArmor;
                _walletService?.PushProfileCash(_activeProfile.Cash);
            }
            catch (Exception ex)
            {
                _logger?.Error(ComponentName, "ApplyLoadoutToPed failed.", ex);
            }
        }

        /// <summary>
        /// When true, <see cref="ForceAutoSave"/> still persists profile fields (such as BankBalance)
        /// but skips reading live ped coordinates/health/weapons/cash. Used during profile switches and
        /// Character Creator preview teardown so a preview or newly-spawned ped never overwrites the
        /// outgoing profile's saved state.
        /// </summary>
        public bool SuppressPedSync { get; set; }

        /// <summary>
        /// Synchronizes live ped state (when alive) and atomically writes the bound profile to disk.
        /// </summary>
        public void ForceAutoSave(string reason)
        {
            if (_activeProfile == null)
            {
                return;
            }

            string safeReason = string.IsNullOrWhiteSpace(reason) ? "unspecified" : reason;

            try
            {
                if (!SuppressPedSync)
                {
                    _walletService?.SyncObservedCashDelta(_activeProfile);
                    SyncFromPed();
                }

                _profileStore.SaveProfile(_activeProfile);
                _resetAutoSaveBaseline = true;

                if (string.Equals(safeReason, "periodic", StringComparison.OrdinalIgnoreCase))
                {
                    _logger?.Debug(ComponentName, $"Auto-saved profile '{_activeProfile.Id}' (reason={safeReason}).");
                }
                else
                {
                    _logger?.Info(ComponentName, $"Auto-saved profile '{_activeProfile.Id}' (reason={safeReason}).");
                }
            }
            catch (Exception ex)
            {
                _logger?.Error(ComponentName, $"ForceAutoSave failed for '{_activeProfile.Id}' (reason={safeReason}).", ex);
            }
        }

        /// <summary>
        /// Applies a bounded Maze Bank balance delta to the active profile, persists immediately,
        /// and optionally records the transaction in the phone banking ledger.
        /// </summary>
        public bool TryApplyBankDelta(
            int delta,
            string saveReason,
            Action<string, int> onRecordTransaction = null,
            string txTitle = null)
        {
            if (_activeProfile == null)
            {
                return false;
            }

            if (!EconomyService.TryComputeNextBankBalance(_activeProfile.BankBalance, delta, out int next))
            {
                return false;
            }

            _activeProfile.BankBalance = next;
            ForceAutoSave(string.IsNullOrWhiteSpace(saveReason) ? "bank-tx" : saveReason);
            if (onRecordTransaction != null && !string.IsNullOrWhiteSpace(txTitle))
            {
                onRecordTransaction(txTitle, delta);
            }

            return true;
        }

        private void ResetTimers()
        {
            _hasAutoSaveBaseline = false;
            _lastAutoSaveMs = 0;
            _resetAutoSaveBaseline = false;
            _hasPlayTimeBaseline = false;
            _lastPlayTimeTickMs = 0;
            _pendingPlayTimeMs = 0;
        }

        private void AccumulatePlayTime(long nowMs)
        {
            if (Game.IsPaused)
            {
                _lastPlayTimeTickMs = nowMs;
                _hasPlayTimeBaseline = true;
                return;
            }

            if (_hasPlayTimeBaseline && nowMs > _lastPlayTimeTickMs && _activeProfile.Stats != null)
            {
                long deltaMs = Math.Min(nowMs - _lastPlayTimeTickMs, MaxPlayTimeDeltaMs);
                _pendingPlayTimeMs += deltaMs;
                if (_pendingPlayTimeMs >= 1000)
                {
                    long wholeSeconds = _pendingPlayTimeMs / 1000;
                    _activeProfile.Stats.PlayTimeSeconds += wholeSeconds;
                    _pendingPlayTimeMs %= 1000;
                }
            }

            _lastPlayTimeTickMs = nowMs;
            _hasPlayTimeBaseline = true;
        }

        private static bool IsPedValidAndAlive(Ped ped)
        {
            if (ped == null || !ped.Exists())
            {
                return false;
            }

            return !Game.Player.IsDead && !EvoVNatives.IsPlayerDead() && !ped.IsDead && !EvoVNatives.IsPedInjured(ped.Handle);
        }

        private void SyncWeaponsFromPed(Ped ped, CharacterProfile profile)
        {
            if (profile.Weapons == null)
            {
                profile.Weapons = new List<WeaponLoadoutEntry>();
            }
            else
            {
                profile.Weapons.Clear();
            }

            WeaponHash[] hashes = ped.Weapons.GetAllWeaponHashes();
            if (hashes == null || hashes.Length == 0)
            {
                return;
            }

            var seenHashes = new HashSet<uint>();
            for (int i = 0; i < hashes.Length; i++)
            {
                WeaponHash weaponHash = hashes[i];
                uint rawHash = (uint)weaponHash;
                if (rawHash == 0 || weaponHash == WeaponHash.Unarmed || rawHash == ObjectWeaponHash)
                {
                    continue;
                }

                if (!seenHashes.Add(rawHash))
                {
                    continue;
                }

                Weapon weapon = ped.Weapons[weaponHash];
                if (weapon == null || !weapon.IsPresent)
                {
                    continue;
                }

                int ammo = Math.Max(0, weapon.Ammo);
                int tintIndex = weapon.TintCount > 0 ? Math.Max(0, (int)weapon.Tint) : 0;
                var components = new List<uint>();

                try
                {
                    WeaponComponentCollection availableComponents = weapon.Components;
                    if (availableComponents != null)
                    {
                        foreach (WeaponComponent component in availableComponents)
                        {
                            if (component != null && component.ComponentHash != WeaponComponentHash.Invalid && component.Active)
                            {
                                components.Add((uint)component.ComponentHash);
                            }
                        }
                    }
                }
                catch (Exception ex)
                {
                    _logger?.Warn(ComponentName, $"Failed reading components for weapon 0x{rawHash:X8}: {ex.Message}");
                }

                profile.Weapons.Add(new WeaponLoadoutEntry
                {
                    WeaponHash = rawHash,
                    Ammo = ammo,
                    TintIndex = tintIndex,
                    Components = components
                });
            }
        }

        private void GiveWeaponEntryToPed(Ped ped, WeaponLoadoutEntry entry)
        {
            if (entry == null || entry.WeaponHash == 0)
            {
                return;
            }

            var weaponHash = (WeaponHash)entry.WeaponHash;
            if (weaponHash == WeaponHash.Unarmed || entry.WeaponHash == ObjectWeaponHash)
            {
                return;
            }

            if (!ped.Weapons.IsWeaponValid(weaponHash))
            {
                _logger?.Warn(ComponentName, $"Skipping invalid weapon hash 0x{entry.WeaponHash:X8}.");
                return;
            }

            int ammo = entry.Ammo < 0 ? 0 : entry.Ammo;
            Weapon weapon = ped.Weapons.Give(weaponHash, ammo, false, false);
            if (weapon == null || !weapon.IsPresent)
            {
                return;
            }

            if (entry.Components != null)
            {
                for (int i = 0; i < entry.Components.Count; i++)
                {
                    uint componentHash = entry.Components[i];
                    if (componentHash != 0 && EvoVNatives.DoesWeaponTakeWeaponComponent(entry.WeaponHash, componentHash))
                    {
                        EvoVNatives.GiveWeaponComponentToPed(ped.Handle, entry.WeaponHash, componentHash);
                    }
                }
            }

            EvoVNatives.SetPedAmmo(ped.Handle, entry.WeaponHash, ammo);

            if (entry.TintIndex > 0)
            {
                int tintCount = weapon.TintCount;
                if (tintCount > 0)
                {
                    int safeTint = Math.Min(entry.TintIndex, tintCount - 1);
                    weapon.Tint = (WeaponTint)safeTint;
                }
            }
        }
    }
}
