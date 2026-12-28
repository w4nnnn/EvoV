using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using EvoV.Core;
using EvoV.Diagnostics;
using EvoV.GameBridge;
using EvoV.Interiors;
using EvoV.Inventory;
using EvoV.Minigames;
using EvoV.Persistence;
using EvoV.Phone;
using EvoV.Survival;
using EvoV.UI;
using GTA;
using GTA.Math;
using LemonUI.Tools;
using Alignment = GTA.UI.Alignment;
using Font = GTA.UI.Font;

namespace EvoV.Shops
{
    public sealed partial class ShopModule
    {
        private void DismissClerkForShift(ShopLocation loc)
        {
            if (loc == null)
            {
                return;
            }

            if (_clerkHandles.TryGetValue(loc.Id, out int handle))
            {
                Ped ped = Entity.FromHandle(handle) as Ped;
                CleanupClerkPed(handle, ped);
                _clerkHandles.Remove(loc.Id);
            }

            // Also remove any vanilla GTA V ambient clerk ped behind the counter.
            DeduplicateAmbientClerks(loc, keepHandle: 0, radiusMeters: 2.8f);
        }

        private bool TryAdoptExistingClerk(ShopLocation loc, uint expectedModelHash)
        {
            Ped[] nearby = World.GetNearbyPeds(new Vector3(loc.ClerkX, loc.ClerkY, loc.ClerkZ), 2.6f);
            if (nearby == null || nearby.Length == 0)
            {
                return false;
            }

            Ped adopted = null;
            for (int i = 0; i < nearby.Length; i++)
            {
                Ped p = nearby[i];
                if (p == null || !p.Exists() || p.IsPlayer || !p.IsHuman)
                {
                    continue;
                }

                bool matchesModel = expectedModelHash != 0u && unchecked((uint)p.Model.Hash) == expectedModelHash;
                bool rightBehindCounter = loc.ClerkDistanceSquaredTo(p.Position.X, p.Position.Y, p.Position.Z) <= (1.75f * 1.75f);
                if (!matchesModel && !rightBehindCounter)
                {
                    continue;
                }

                if (adopted == null && !p.IsDead)
                {
                    adopted = p;
                }
                else
                {
                    CleanupClerkPed(p.Handle, p);
                }
            }

            if (adopted == null)
            {
                return false;
            }

            int pedHandle = adopted.Handle;
            EvoVNatives.SetEntityAsMissionEntity(pedHandle, true, true);
            if (loc.RequiresInteriorLoaded)
            {
                EvoVNatives.FreezeEntityPosition(pedHandle, false);
                adopted.Position = new Vector3(loc.ClerkX, loc.ClerkY, loc.ClerkZ);
            }
            EvoVNatives.SetEntityHeading(pedHandle, loc.ClerkHeading);
            EvoVNatives.SetBlockingOfNonTemporaryEvents(pedHandle, true);
            EvoVNatives.SetPedDropsWeaponsWhenDead(pedHandle, false);
            bool hasScenario = !string.IsNullOrWhiteSpace(loc.ClerkScenario);
            if (!loc.CanBeRobbed)
            {
                adopted.IsInvincible = true;
                EvoVNatives.FreezeEntityPosition(pedHandle, true);
            }

            if (hasScenario)
            {
                EnsureClerkSeatedAnim(loc, pedHandle);
            }
            else
            {
                EvoVNatives.TaskStandStill(pedHandle, -1);
            }
            _clerkHandles[loc.Id] = pedHandle;
            _logger?.Debug(ModuleName, $"Adopted existing vanilla clerk for '{loc.Id}' (handle={pedHandle}).");
            return true;
        }

        private void DeduplicateAmbientClerks(ShopLocation loc, int keepHandle, float radiusMeters = 2.6f)
        {
            if (loc == null)
            {
                return;
            }

            if (_clerkModelHash == 0u)
            {
                _clerkModelHash = EvoVNatives.GetHashKey(ShopClerkPolicy.DefaultClerkModelName);
            }

            Ped[] nearby = World.GetNearbyPeds(new Vector3(loc.ClerkX, loc.ClerkY, loc.ClerkZ), radiusMeters);
            if (nearby == null || nearby.Length == 0)
            {
                return;
            }

            for (int i = 0; i < nearby.Length; i++)
            {
                Ped p = nearby[i];
                if (p == null || !p.Exists() || p.IsPlayer || p.Handle == keepHandle || !p.IsHuman)
                {
                    continue;
                }

                uint pedModel = unchecked((uint)p.Model.Hash);
                bool isClerkModel =
                    (_clerkModelHash != 0u && pedModel == _clerkModelHash) ||
                    (_hospitalClerkModelHash != 0u && pedModel == _hospitalClerkModelHash);
                if (isClerkModel)
                {
                    CleanupClerkPed(p.Handle, p);
                }
            }
        }


        private void SyncMloDoorLocks(Vector3 playerPos)
        {
            const float doorSyncRadiusSq = 40f * 40f;
            for (int i = 0; i < _locations.Count; i++)
            {
                ShopLocation loc = _locations[i];
                if (loc == null || loc.DoorLocks == null || loc.DoorLocks.Count == 0)
                {
                    continue;
                }

                if (loc.DistanceSquaredTo(playerPos.X, playerPos.Y, playerPos.Z) > doorSyncRadiusSq)
                {
                    continue;
                }

                if (!IsLocationAvailable(loc))
                {
                    continue;
                }

                for (int d = 0; d < loc.DoorLocks.Count; d++)
                {
                    ShopDoorLockSpec door = loc.DoorLocks[d];
                    bool desiredLocked = (_devDoorLocks != null &&
                        _devDoorLocks.TryGetOverride(door.ModelHash, door.X, door.Y, door.Z, out bool devLocked))
                        ? devLocked
                        : door.Locked;
                    EvoVNatives.SetStateOfClosestDoorOfType(door.ModelHash, door.X, door.Y, door.Z, desiredLocked, 0.0f, false);
                    EvoVNatives.SetLockedUnstreamedInDoorOfType(door.ModelHash, door.X, door.Y, door.Z, desiredLocked);
                }
            }

            if (_devDoorLocks != null && _devDoorLocks.Count > 0)
            {
                const float devSyncRadiusSq = 50f * 50f;
                IReadOnlyList<DevDoorOverride> overrides = _devDoorLocks.GetAll();
                for (int i = 0; i < overrides.Count; i++)
                {
                    DevDoorOverride entry = overrides[i];
                    float dx = entry.X - playerPos.X;
                    float dy = entry.Y - playerPos.Y;
                    float dz = entry.Z - playerPos.Z;
                    if (dx * dx + dy * dy + dz * dz > devSyncRadiusSq)
                    {
                        continue;
                    }

                    EvoVNatives.SetStateOfClosestDoorOfType(entry.ModelHash, entry.X, entry.Y, entry.Z, entry.Locked, 0.0f, false);
                    EvoVNatives.SetLockedUnstreamedInDoorOfType(entry.ModelHash, entry.X, entry.Y, entry.Z, entry.Locked);
                }
            }
        }

        private void SyncNearbyClerks(Vector3 playerPos)
        {
            bool anyRetailNeedsSpawn = false;
            bool anyHospitalNeedsSpawn = false;
            int inGameHour = EvoVNatives.GetClockHours();
            for (int i = 0; i < _locations.Count; i++)
            {
                ShopLocation loc = _locations[i];
                if (!IsLocationAvailable(loc))
                {
                    continue;
                }

                bool hasHandle = _clerkHandles.TryGetValue(loc.Id, out int handle);
                Ped existing = hasHandle ? Entity.FromHandle(handle) as Ped : null;
                bool exists = existing != null && existing.Exists();
                bool isThisStoreBeingRobbed = _activeRobbery != null && string.Equals(_activeRobbery.Store.Id, loc.Id, StringComparison.Ordinal);
                bool isThisStoreOnShift = _shiftController.IsShiftActive && string.Equals(_shiftController.ActiveStoreId, loc.Id, StringComparison.Ordinal);

                if (hasHandle && !exists)
                {
                    _unregisterNpcIdentity?.Invoke(handle);
                    _clerkHandles.Remove(loc.Id);
                    _clerkSpawnedModelHashes.Remove(loc.Id);
                    _clerkSpawnedStaffIds.Remove(loc.Id);
                    hasHandle = false;
                }

                // Player-managed retail stores only spawn a clerk when a hired cashier is actively on duty for this shift.
                bool isManagedRetail = loc.Brand != ShopBrand.HospitalPharmacy && _businessService.IsPlayerManaged(loc.Id);
                ShopStaffMember activeStaff = isManagedRetail ? _businessService.GetActiveStaffForHour(loc.Id, inGameHour) : null;
                uint staffModelHash = 0u;
                if (activeStaff != null && !string.IsNullOrWhiteSpace(activeStaff.PedModelName))
                {
                    staffModelHash = EvoVNatives.GetHashKey(activeStaff.PedModelName);
                }

                float distSq = loc.ClerkDistanceSquaredTo(playerPos.X, playerPos.Y, playerPos.Z);
                bool unstaffedManagedStore = isManagedRetail && activeStaff == null;
                bool shouldExist = !isThisStoreOnShift && !unstaffedManagedStore && ShopClerkPolicy.ShouldClerkBeSpawned(hasHandle, distSq);

                // If shift changed or staff model changed while clerk is spawned, swap ped cleanly.
                if (shouldExist && hasHandle && staffModelHash != 0u
                    && _clerkSpawnedModelHashes.TryGetValue(loc.Id, out uint currentHash)
                    && currentHash != staffModelHash)
                {
                    CleanupClerkPed(handle, existing);
                    _clerkHandles.Remove(loc.Id);
                    _clerkSpawnedModelHashes.Remove(loc.Id);
                    _clerkSpawnedStaffIds.Remove(loc.Id);
                    hasHandle = false;
                }

                if (shouldExist && !hasHandle && !isThisStoreBeingRobbed)
                {
                    if (loc.Brand == ShopBrand.HospitalPharmacy)
                    {
                        anyHospitalNeedsSpawn = true;
                    }
                    else if (staffModelHash == 0u)
                    {
                        anyRetailNeedsSpawn = true;
                    }

                    TrySpawnClerk(loc, staffModelHash, activeStaff);
                }
                else if (!shouldExist && hasHandle)
                {
                    CleanupClerkPed(handle, existing);
                    _clerkHandles.Remove(loc.Id);
                    _clerkSpawnedModelHashes.Remove(loc.Id);
                    _clerkSpawnedStaffIds.Remove(loc.Id);
                }
                else if (shouldExist && hasHandle)
                {
                    // Keep hired staff NPC interaction name in sync even if a new staff shares the same ped model.
                    if (activeStaff != null)
                    {
                        string desiredStaffKey = (activeStaff.Id ?? string.Empty) + "|" + (activeStaff.Name ?? string.Empty);
                        if (!_clerkSpawnedStaffIds.TryGetValue(loc.Id, out string boundKey)
                            || !string.Equals(boundKey, desiredStaffKey, StringComparison.Ordinal))
                        {
                            _registerNpcIdentity?.Invoke(handle, activeStaff.Name, "Kasir " + loc.Name);
                            _clerkSpawnedStaffIds[loc.Id] = desiredStaffKey;
                        }
                    }

                    if (distSq <= (16f * 16f))
                    {
                        DeduplicateAmbientClerks(loc, keepHandle: handle);
                        EnsureClerkSeatedAnim(loc, handle);
                    }
                }
                else if ((isThisStoreOnShift || unstaffedManagedStore) && distSq <= (16f * 16f))
                {
                    DeduplicateAmbientClerks(loc, keepHandle: 0, radiusMeters: 2.8f);
                }
            }

            if (!anyRetailNeedsSpawn && _clerkModelRequested && _clerkModelHash != 0u)
            {
                EvoVNatives.SetModelAsNoLongerNeeded(unchecked((int)_clerkModelHash));
                _clerkModelRequested = false;
            }

            if (!anyHospitalNeedsSpawn && _hospitalClerkModelRequested && _hospitalClerkModelHash != 0u)
            {
                EvoVNatives.SetModelAsNoLongerNeeded(unchecked((int)_hospitalClerkModelHash));
                _hospitalClerkModelRequested = false;
            }
        }

        private void TrySpawnClerk(ShopLocation loc, uint overrideModelHash = 0u, ShopStaffMember activeStaff = null)
        {
            bool isHospital = loc.Brand == ShopBrand.HospitalPharmacy;
            bool isCustomStaff = !isHospital && overrideModelHash != 0u;
            uint modelHash;
            bool modelRequested;
            if (isHospital)
            {
                if (_hospitalClerkModelHash == 0u)
                {
                    _hospitalClerkModelHash = EvoVNatives.GetHashKey(ShopClerkPolicy.HospitalClerkModelName);
                }

                modelHash = _hospitalClerkModelHash;
                modelRequested = _hospitalClerkModelRequested;
            }
            else if (isCustomStaff)
            {
                modelHash = overrideModelHash;
                modelRequested = _requestedStaffModels.Contains(overrideModelHash);
            }
            else
            {
                if (_clerkModelHash == 0u)
                {
                    _clerkModelHash = EvoVNatives.GetHashKey(ShopClerkPolicy.DefaultClerkModelName);
                }

                modelHash = _clerkModelHash;
                modelRequested = _clerkModelRequested;
            }

            if (modelHash == 0u)
            {
                return;
            }

            // Adopt any existing vanilla GTA V clerk ped behind the counter instead of spawning a duplicate.
            if (!isCustomStaff && TryAdoptExistingClerk(loc, modelHash))
            {
                _clerkSpawnedModelHashes[loc.Id] = modelHash;
                return;
            }

            int modelInt = unchecked((int)modelHash);
            if (!EvoVNatives.HasModelLoaded(modelInt))
            {
                if (!modelRequested)
                {
                    EvoVNatives.RequestModel(modelInt);
                    if (isHospital)
                    {
                        _hospitalClerkModelRequested = true;
                    }
                    else if (isCustomStaff)
                    {
                        _requestedStaffModels.Add(modelHash);
                    }
                    else
                    {
                        _clerkModelRequested = true;
                    }
                }

                return;
            }

            EvoVNatives.RequestCollisionAtCoord(loc.ClerkX, loc.ClerkY, loc.ClerkZ);
            int pedHandle = EvoVNatives.CreatePed(
                CivilianPedType,
                modelHash,
                loc.ClerkX,
                loc.ClerkY,
                loc.ClerkZ,
                loc.ClerkHeading);
            if (pedHandle == 0)
            {
                return;
            }

            EvoVNatives.SetEntityAsMissionEntity(pedHandle, true, true);
            EvoVNatives.SetEntityHeading(pedHandle, loc.ClerkHeading);
            EvoVNatives.SetBlockingOfNonTemporaryEvents(pedHandle, true);
            EvoVNatives.SetPedDropsWeaponsWhenDead(pedHandle, false);
            bool hasScenario = !string.IsNullOrWhiteSpace(loc.ClerkScenario);
            if (!loc.CanBeRobbed)
            {
                Ped spawnedPed = Entity.FromHandle(pedHandle) as Ped;
                if (spawnedPed != null && spawnedPed.Exists())
                {
                    spawnedPed.IsInvincible = true;
                }

                EvoVNatives.FreezeEntityPosition(pedHandle, true);
            }

            if (hasScenario)
            {
                EnsureClerkSeatedAnim(loc, pedHandle);
            }
            else
            {
                EvoVNatives.TaskStandStill(pedHandle, -1);
            }

            _clerkHandles[loc.Id] = pedHandle;
            _clerkSpawnedModelHashes[loc.Id] = modelHash;
            if (activeStaff != null && !string.IsNullOrWhiteSpace(activeStaff.Name))
            {
                _registerNpcIdentity?.Invoke(pedHandle, activeStaff.Name, "Kasir " + loc.Name);
                _clerkSpawnedStaffIds[loc.Id] = (activeStaff.Id ?? string.Empty) + "|" + activeStaff.Name;
            }
            else
            {
                _clerkSpawnedStaffIds.Remove(loc.Id);
            }

            if (isCustomStaff && _requestedStaffModels.Remove(modelHash))
            {
                EvoVNatives.SetModelAsNoLongerNeeded(modelInt);
            }

            _logger?.Debug(ModuleName, $"Spawned shop clerk for '{loc.Id}' (handle={pedHandle}, customStaff={isCustomStaff}).");
        }

        private static void EnsureClerkSeatedAnim(ShopLocation loc, int pedHandle)
        {
            if (loc == null || pedHandle == 0 || string.IsNullOrWhiteSpace(loc.ClerkScenario))
            {
                return;
            }

            string animDict = loc.ClerkScenario;
            const string animName = "base";
            if (!EvoVNatives.HasAnimDictLoaded(animDict))
            {
                EvoVNatives.RequestAnimDict(animDict);
                return;
            }

            if (!EvoVNatives.IsEntityPlayingAnim(pedHandle, animDict, animName, 3))
            {
                EvoVNatives.SetEntityHeading(pedHandle, loc.ClerkHeading);
                EvoVNatives.TaskPlayAnim(pedHandle, animDict, animName, 8.0f, -8.0f, -1, 1);
            }
        }

        private void RemoveAllClerks()
        {
            if (_clerkHandles.Count > 0)
            {
                foreach (KeyValuePair<string, int> kv in _clerkHandles)
                {
                    Ped ped = Entity.FromHandle(kv.Value) as Ped;
                    CleanupClerkPed(kv.Value, ped);
                }

                _clerkHandles.Clear();
                _clerkSpawnedModelHashes.Clear();
                _clerkSpawnedStaffIds.Clear();
            }

            if (_clerkModelRequested && _clerkModelHash != 0u)
            {
                try
                {
                    EvoVNatives.SetModelAsNoLongerNeeded(unchecked((int)_clerkModelHash));
                }
                catch
                {
                    // Ignore cleanup errors during abort.
                }

                _clerkModelRequested = false;
            }

            if (_hospitalClerkModelRequested && _hospitalClerkModelHash != 0u)
            {
                try
                {
                    EvoVNatives.SetModelAsNoLongerNeeded(unchecked((int)_hospitalClerkModelHash));
                }
                catch
                {
                    // Ignore cleanup errors during abort.
                }

                _hospitalClerkModelRequested = false;
            }
        }

        private void CleanupClerkPed(int handle, Ped ped)
        {
            if (handle != 0)
            {
                _unregisterNpcIdentity?.Invoke(handle);
            }

            try
            {
                if (handle != 0)
                {
                    EvoVNatives.FreezeEntityPosition(handle, false);
                }

                if (ped != null && ped.Exists())
                {
                    ped.Delete();
                }
                else if (handle != 0)
                {
                    EvoVNatives.SetPedAsNoLongerNeeded(handle);
                }
            }
            catch
            {
                // Ignore entity cleanup errors during script abort or unload.
            }
        }

        private void CreateBlips()
        {
            RemoveAllBlips();
            long nowUnix = DateTimeOffset.UtcNow.ToUnixTimeSeconds();

            for (int i = 0; i < _locations.Count; i++)
            {
                ShopLocation loc = _locations[i];
                if (!IsLocationAvailable(loc))
                {
                    continue;
                }

                int blip = EvoVNatives.AddBlipForCoord(loc.CounterX, loc.CounterY, loc.CounterZ);
                if (blip == 0)
                {
                    continue;
                }

                bool onCooldown = loc.CanBeRobbed && _robberyState.IsStoreOnCooldown(loc.Id, nowUnix);
                ShopBusinessStatus bizStatus = loc.CanBeRobbed ? _businessService.GetStatus(loc.Id) : ShopBusinessStatus.Available;
                EvoVNatives.SetBlipSprite(blip, loc.BlipSprite);
                EvoVNatives.SetBlipColour(blip, ResolveBlipColor(loc, onCooldown, bizStatus));
                EvoVNatives.SetBlipScale(blip, bizStatus != ShopBusinessStatus.Available ? 0.90f : 0.80f);
                EvoVNatives.SetBlipAsShortRange(blip, bizStatus == ShopBusinessStatus.Available && loc.BlipShortRange);
                EvoVNatives.SetBlipName(blip, ResolveBlipName(loc, onCooldown, bizStatus));

                _blipByStoreId[loc.Id] = blip;
                _blipCooldownVisual[loc.Id] = onCooldown;
                _blipBusinessVisual[loc.Id] = bizStatus;
                _blipHandles.Add(blip);
            }

            _blipsCreated = true;
            _logger?.Debug(ModuleName, $"Created {_blipHandles.Count} protected shop & hospital pharmacy blips.");
        }

        private void SyncBlipCooldownVisuals(long nowUnix)
        {
            if (!_blipsCreated)
            {
                return;
            }

            for (int i = 0; i < _locations.Count; i++)
            {
                ShopLocation loc = _locations[i];
                if (loc == null || !_blipByStoreId.TryGetValue(loc.Id, out int blip) || blip == 0)
                {
                    continue;
                }

                bool onCooldown = loc.CanBeRobbed && _robberyState.IsStoreOnCooldown(loc.Id, nowUnix);
                ShopBusinessStatus bizStatus = loc.CanBeRobbed ? _businessService.GetStatus(loc.Id) : ShopBusinessStatus.Available;
                bool prevCooldown = _blipCooldownVisual.TryGetValue(loc.Id, out bool prevC) && prevC;
                ShopBusinessStatus prevBiz = _blipBusinessVisual.TryGetValue(loc.Id, out ShopBusinessStatus prevB) ? prevB : ShopBusinessStatus.Available;
                if (prevCooldown == onCooldown && prevBiz == bizStatus)
                {
                    continue;
                }

                _blipCooldownVisual[loc.Id] = onCooldown;
                _blipBusinessVisual[loc.Id] = bizStatus;
                if (EvoVNatives.DoesBlipExist(blip))
                {
                    EvoVNatives.SetBlipColour(blip, ResolveBlipColor(loc, onCooldown, bizStatus));
                    EvoVNatives.SetBlipScale(blip, bizStatus != ShopBusinessStatus.Available ? 0.90f : 0.80f);
                    EvoVNatives.SetBlipAsShortRange(blip, bizStatus == ShopBusinessStatus.Available && loc.BlipShortRange);
                    EvoVNatives.SetBlipName(blip, ResolveBlipName(loc, onCooldown, bizStatus));
                }
            }
        }

        private static int ResolveBlipColor(ShopLocation loc, bool onCooldown, ShopBusinessStatus bizStatus)
        {
            if (onCooldown)
            {
                return ShopLocation.BlipColorCooldown;
            }

            if (bizStatus == ShopBusinessStatus.Owned)
            {
                return BlipColorOwnedBusiness;
            }

            if (bizStatus == ShopBusinessStatus.Leased)
            {
                return BlipColorLeasedBusiness;
            }

            return loc.BlipColor;
        }

        private static string ResolveBlipName(ShopLocation loc, bool onCooldown, ShopBusinessStatus bizStatus)
        {
            string baseName = loc.RequiresInteriorLoaded ? loc.Name : ShopCatalog.BrandBlipName(loc.Brand);
            if (onCooldown)
            {
                return baseName + " (Tutup)";
            }

            if (bizStatus == ShopBusinessStatus.Owned)
            {
                return baseName + " (Milikmu)";
            }

            if (bizStatus == ShopBusinessStatus.Leased)
            {
                return baseName + " (Sewa)";
            }

            return baseName;
        }

        private void RemoveAllBlips()
        {
            if (_blipHandles.Count > 0)
            {
                foreach (int blip in _blipHandles)
                {
                    try
                    {
                        if (EvoVNatives.DoesBlipExist(blip))
                        {
                            EvoVNatives.RemoveBlip(blip);
                        }
                    }
                    catch
                    {
                        // Ignore cleanup errors during abort.
                    }
                }

                _blipHandles.Clear();
            }

            _blipByStoreId.Clear();
            _blipCooldownVisual.Clear();
            _blipBusinessVisual.Clear();
            _blipsCreated = false;
        }
    }
}
