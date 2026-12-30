using System;
using System.Collections.Generic;
using EvoV.Core;
using EvoV.GameBridge;
using EvoV.UI;
using GTA;
using GTA.Math;

namespace EvoV.Gangs
{
    public sealed partial class GangModule
    {
        public const int DefaultBackupSquadSize = 3;
        public const int MaxActiveBackupPeds = 6;
        public const long BackupCooldownMs = 45_000;

        private readonly List<Ped> _backupPeds = new List<Ped>();
        private readonly Dictionary<int, int> _backupBlipHandles = new Dictionary<int, int>();
        private long _lastBackupCallMs = -BackupCooldownMs;

        public int ActiveBackupCount
        {
            get
            {
                PruneBackupPeds();
                return _backupPeds.Count;
            }
        }

        public GangOperationResult TryCallBackup(long nowMs, int squadSize = DefaultBackupSquadSize)
        {
            if (!_service.HasGang)
            {
                EvoVToast.Post("TurfNet: Gabung atau buat gang dulu untuk memanggil backup.", EvoVToastTone.Warning);
                return new GangOperationResult(false, "Belum tergabung dalam gang.");
            }

            if (nowMs - _lastBackupCallMs < BackupCooldownMs)
            {
                long remainSec = Math.Max(1, (BackupCooldownMs - (nowMs - _lastBackupCallMs)) / 1000);
                EvoVToast.Post($"TurfNet: Backup masih cooldown ({remainSec} detik lagi).", EvoVToastTone.Warning);
                return new GangOperationResult(false, "Backup sedang cooldown.");
            }

            PruneBackupPeds();
            int room = Math.Max(0, MaxActiveBackupPeds - _backupPeds.Count);
            if (room <= 0)
            {
                EvoVToast.Post($"TurfNet: Jumlah backup aktif sudah penuh ({MaxActiveBackupPeds} orang).", EvoVToastTone.Warning);
                return new GangOperationResult(false, "Slot backup penuh.");
            }

            int requested = Math.Min(room, Math.Max(1, squadSize));
            int cost = _service.GetBackupCost(requested);

            Ped player = Game.Player.Character;
            if (player == null || !player.Exists() || player.IsDead)
            {
                return new GangOperationResult(false, "Pemain tidak valid.");
            }

            GangDefinition playerGang = _service.GetPlayerGang();
            if (playerGang == null)
            {
                return new GangOperationResult(false, "Data gang tidak ditemukan.");
            }

            if (_tryApplyBankDelta != null && !_tryApplyBankDelta(-cost, "gang-backup", $"Backup Gang ({requested} orang)"))
            {
                EvoVToast.Post($"TurfNet: Saldo bank tidak cukup (butuh ${cost:N0}).", EvoVToastTone.Warning);
                return new GangOperationResult(false, $"Saldo tidak cukup (${cost:N0}).");
            }

            EnsureWarRelationshipGroups(player.Handle);
            int playerGroupId = EvoVNatives.GetPlayerGroup(EvoVNatives.GetPlayerId());
            EvoVNatives.SetGroupSeparationRange(playerGroupId, 120f);
            int spawned = 0;

            for (int i = 0; i < requested; i++)
            {
                double angle = (Math.PI * 2.0 * i / requested) + SharedRng.Instance.NextDouble() * 0.6;
                float dist = 10f + (float)(SharedRng.Instance.NextDouble() * 8f);
                Vector3 probe = new Vector3(
                    player.Position.X + (float)Math.Cos(angle) * dist,
                    player.Position.Y + (float)Math.Sin(angle) * dist,
                    player.Position.Z);
                Vector3 spawnPos = World.GetNextPositionOnSidewalk(probe);
                if (spawnPos == Vector3.Zero ||
                    Math.Abs(spawnPos.Z - player.Position.Z) > 6f ||
                    EvoVNatives.GetInteriorAtCoords(spawnPos.X, spawnPos.Y, spawnPos.Z) != 0)
                {
                    if (EvoVNatives.TryGetClosestVehicleNode(probe.X, probe.Y, player.Position.Z, out Vector3 roadPos) &&
                        roadPos != Vector3.Zero &&
                        Math.Abs(roadPos.Z - player.Position.Z) <= 8f)
                    {
                        spawnPos = roadPos;
                    }
                    else
                    {
                        spawnPos = player.Position + new Vector3((float)Math.Cos(angle) * 4f, (float)Math.Sin(angle) * 4f, 0f);
                    }
                }

                string modelName = playerGang.PedModels.Count > 0
                    ? playerGang.PedModels[SharedRng.Instance.Next(playerGang.PedModels.Count)]
                    : "g_m_y_famca_01";

                try
                {
                    var model = new Model(modelName);
                    if (!model.IsLoaded)
                    {
                        model.Request(500);
                    }

                    if (!model.IsLoaded)
                    {
                        continue;
                    }

                    int allyHandle = EvoVNatives.CreatePed(26, unchecked((uint)model.Hash), spawnPos.X, spawnPos.Y, spawnPos.Z, 0f);
                    model.MarkAsNoLongerNeeded();
                    Ped ally = allyHandle != 0 ? Entity.FromHandle(allyHandle) as Ped : null;
                    if (ally == null || !ally.Exists())
                    {
                        continue;
                    }

                    EvoVNatives.SetEntityAsMissionEntity(ally.Handle, true, true);
                    ConfigureWarPed(ally, playerGang, strengthLevel: 2, isEnemy: false, i);
                    EvoVNatives.SetPedAsGroupMember(ally.Handle, playerGroupId);
                    int blip = CreateProtectedPedBlip(ally.Handle, colour: 3, scale: 0.72f);
                    if (blip != 0)
                    {
                        _backupBlipHandles[ally.Handle] = blip;
                    }

                    _backupPeds.Add(ally);
                    _protectedGangPedHandles.Add(ally.Handle);
                    spawned++;
                }
                catch (Exception ex)
                {
                    _logger?.Warn("GangModule", $"Failed spawning backup ped '{modelName}': {ex.Message}");
                }
            }

            _lastBackupCallMs = nowMs;
            PlayWarAudioCue("CHECKPOINT_NORMAL", "HUD_MINI_GAME_SOUNDSET");
            EvoVToast.Post($"TurfNet: {spawned} anggota backup {playerGang.Name} bergabung! (-${cost:N0})", EvoVToastTone.Success);
            return new GangOperationResult(true, $"{spawned} anggota backup bergabung.", cost);
        }

        private void PruneBackupPeds()
        {
            for (int i = _backupPeds.Count - 1; i >= 0; i--)
            {
                Ped ped = _backupPeds[i];
                if (ped == null || !ped.Exists() || ped.IsDead)
                {
                    if (ped != null)
                    {
                        int handle = ped.Handle;
                        if (_backupBlipHandles.TryGetValue(handle, out int blip))
                        {
                            RemoveProtectedPedBlip(blip);
                            _backupBlipHandles.Remove(handle);
                        }

                        _protectedGangPedHandles.Remove(handle);
                        try
                        {
                            if (ped.Exists())
                            {
                                EvoVNatives.RemovePedFromGroup(handle);
                                ped.MarkAsNoLongerNeeded();
                            }
                        }
                        catch
                        {
                            // Ignore cleanup errors.
                        }
                    }

                    _backupPeds.RemoveAt(i);
                }
            }
        }

        private void CleanupBackupPeds()
        {
            for (int i = 0; i < _backupPeds.Count; i++)
            {
                Ped ped = _backupPeds[i];
                if (ped == null) continue;
                int handle = ped.Handle;
                if (_backupBlipHandles.TryGetValue(handle, out int blip))
                {
                    RemoveProtectedPedBlip(blip);
                    _backupBlipHandles.Remove(handle);
                }

                _protectedGangPedHandles.Remove(handle);
                try
                {
                    if (ped.Exists())
                    {
                        EvoVNatives.RemovePedFromGroup(handle);
                        ped.MarkAsNoLongerNeeded();
                    }
                }
                catch
                {
                    // Ignore cleanup errors.
                }
            }

            _backupPeds.Clear();
            _backupBlipHandles.Clear();
        }
    }
}
