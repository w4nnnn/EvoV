using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Windows.Forms;
using EvoV.AI;
using EvoV.Character;
using EvoV.Core;
using EvoV.Diagnostics;
using EvoV.GameBridge;
using EvoV.Persistence;
using EvoV.Sandbox;
using EvoV.Survival;
using EvoV.UI;
using GTA;
using GTA.Math;
using GTA.UI;
using LemonUI;

namespace EvoV
{
    public sealed partial class EvoVScript
    {
        private bool CaptureStorySnapshot()
        {
            if (_isSandboxActive || _storySnapshot.IsCaptured)
            {
                return _storySnapshot.IsCaptured;
            }

            Ped ped = Game.Player?.Character;
            if (ped == null || !ped.Exists())
            {
                _logger.Warn(ComponentName, "Cannot capture StorySnapshot: player character ped does not exist.");
                return false;
            }

            Vector3 pos = ped.Position;
            _storySnapshot.Capture(
                ped.Model.Hash,
                pos.X,
                pos.Y,
                pos.Z,
                ped.Heading,
                ped.Health,
                ped.Armor);

            _logger.Info(
                ComponentName,
                $"Captured StorySnapshot (model=0x{_storySnapshot.ModelHash:X8}, pos=({_storySnapshot.X:F1}, {_storySnapshot.Y:F1}, {_storySnapshot.Z:F1}), hp={_storySnapshot.Health}, armor={_storySnapshot.Armor}).");
            return true;
        }

        private void RestoreStorySnapshot()
        {
            if (!_storySnapshot.IsCaptured)
            {
                return;
            }

            try
            {
                var snapshotModel = new Model(_storySnapshot.ModelHash);
                if (!snapshotModel.IsInCdImage || !snapshotModel.IsPed)
                {
                    _logger.Warn(ComponentName, $"StorySnapshot model 0x{_storySnapshot.ModelHash:X8} is invalid or missing from CD image.");
                }
                else if (_isAborting || !IsRunning)
                {
                    // Script.Yield()/Wait() throws outside an active script loop, so never call Model.Request(int) during abort.
                    if (snapshotModel.IsLoaded || EvoVNatives.HasModelLoaded(_storySnapshot.ModelHash))
                    {
                        int playerId = Game.Player != null ? Game.Player.Handle : EvoVNatives.GetPlayerId();
                        EvoVNatives.SetPlayerModel(playerId, _storySnapshot.ModelHash);
                        EvoVNatives.SetModelAsNoLongerNeeded(_storySnapshot.ModelHash);
                    }
                    else
                    {
                        EvoVNatives.RequestModel(_storySnapshot.ModelHash);
                        _logger.Warn(
                            ComponentName,
                            $"StorySnapshot model 0x{_storySnapshot.ModelHash:X8} was unloaded during abort; issued non-blocking REQUEST_MODEL without yielding.");
                    }
                }
                else if (Game.Player == null || !Game.Player.ChangeModel(snapshotModel))
                {
                    _logger.Warn(ComponentName, $"Game.Player.ChangeModel failed while restoring StorySnapshot model 0x{_storySnapshot.ModelHash:X8}.");
                }

                Ped ped = Game.Player?.Character;
                if (ped != null && ped.Exists())
                {
                    EvoVNatives.ClearPedTasksImmediately(ped.Handle);
                    EvoVNatives.RequestCollisionAtCoord(_storySnapshot.X, _storySnapshot.Y, _storySnapshot.Z);
                    EvoVNatives.SetEntityCoordsNoOffset(ped.Handle, _storySnapshot.X, _storySnapshot.Y, _storySnapshot.Z);
                    EvoVNatives.SetEntityHeading(ped.Handle, _storySnapshot.Heading);

                    if (_storySnapshot.Health > 0)
                    {
                        int targetMaxHealth = Math.Max(ped.MaxHealth, _storySnapshot.Health);
                        if (ped.MaxHealth < targetMaxHealth)
                        {
                            ped.MaxHealth = targetMaxHealth;
                        }

                        EvoVNatives.SetEntityHealth(ped.Handle, _storySnapshot.Health);
                    }

                    int maxArmor = Math.Max(0, Game.Player != null ? Game.Player.MaxArmor : 100);
                    int targetArmor = Math.Max(0, _storySnapshot.Armor);
                    if (maxArmor > 0 && targetArmor > maxArmor)
                    {
                        targetArmor = maxArmor;
                    }

                    ped.Armor = targetArmor;
                }
                else
                {
                    _logger.Warn(ComponentName, "Player character ped unavailable while restoring StorySnapshot position and vitals.");
                }

                _logger.Info(ComponentName, $"Restored StorySnapshot (model=0x{_storySnapshot.ModelHash:X8}).");
            }
            catch (Exception ex)
            {
                _logger.Error(ComponentName, $"RestoreStorySnapshot failed ({BuildDiagnosticContext()}).", ex);
            }
            finally
            {
                _storySnapshot.Clear();
            }
        }

        private CharacterProfile ResolveInitialProfile()
        {
            if (!string.IsNullOrWhiteSpace(_config.LastActiveProfileId))
            {
                CharacterProfile last = _profileStore.LoadProfile(_config.LastActiveProfileId);
                if (last != null)
                {
                    return last;
                }
            }

            IReadOnlyList<CharacterProfile> profiles = _profileStore.ListProfiles();
            return profiles.Count > 0 ? profiles[0] : null;
        }

        private void PersistLastActiveProfileId(string profileId)
        {
            string safeId = profileId ?? string.Empty;
            if (string.Equals(_config.LastActiveProfileId, safeId, StringComparison.OrdinalIgnoreCase))
            {
                return;
            }

            _config.LastActiveProfileId = safeId;
            try
            {
                _configStore.Save(_config);
            }
            catch (Exception ex)
            {
                _logger.Error(ComponentName, "Failed to persist LastActiveProfileId to config.json.", ex);
            }
        }

        private static void TeleportPedToProfileSpawn(CharacterProfile profile)
        {
            Ped ped = Game.Player?.Character;
            if (ped == null || !ped.Exists())
            {
                return;
            }

            EvoVNatives.ClearPedTasksImmediately(ped.Handle);
            EvoVNatives.RequestCollisionAtCoord(profile.SpawnX, profile.SpawnY, profile.SpawnZ);
            EvoVNatives.SetEntityCoordsNoOffset(ped.Handle, profile.SpawnX, profile.SpawnY, profile.SpawnZ);
            EvoVNatives.SetEntityHeading(ped.Handle, profile.SpawnHeading);
        }

        private Keys GetToggleMenuKey()
        {
            return GetCachedKey(_config?.ToggleMenuKey, Keys.F7, ref _cachedToggleKeyRaw, ref _cachedToggleKey);
        }

        private Keys GetCarryKey()
        {
            return GetCachedKey(_config?.CarryBodyKey, Keys.G, ref _cachedCarryKeyRaw, ref _cachedCarryKey);
        }

        private Keys GetRestrainKey()
        {
            return GetCachedKey(_config?.RestrainKey, Keys.T, ref _cachedRestrainKeyRaw, ref _cachedRestrainKey);
        }

        private Keys GetInventoryKey()
        {
            return GetCachedKey(_config?.InventoryToggleKey, Keys.I, ref _cachedInventoryKeyRaw, ref _cachedInventoryKey);
        }

        private Keys GetPhoneKey()
        {
            return GetCachedKey(_config?.PhoneToggleKey, Keys.P, ref _cachedPhoneKeyRaw, ref _cachedPhoneKey);
        }

        private static Keys GetCachedKey(string configured, Keys fallback, ref string cachedRaw, ref Keys cachedKey)
        {
            if (!string.Equals(configured, cachedRaw, StringComparison.Ordinal))
            {
                cachedRaw = configured;
                cachedKey = ParseKey(configured, fallback);
            }

            return cachedKey;
        }

        private static Keys ParseKey(string rawKey, Keys fallback)
        {
            if (!string.IsNullOrWhiteSpace(rawKey)
                && Enum.TryParse(rawKey.Trim(), ignoreCase: true, out Keys parsed)
                && parsed != Keys.None)
            {
                return parsed;
            }

            return fallback;
        }
    }
}
