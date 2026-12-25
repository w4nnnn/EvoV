using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using System.Windows.Forms;
using EvoV.Core;
using EvoV.Diagnostics;
using EvoV.GameBridge;
using EvoV.Inventory;
using EvoV.Phone;
using GTA;
using GTA.Math;

namespace EvoV.AI
{
    public sealed partial class NpcInteractionModule
    {
        public bool TrySummonContact(PhoneNpcContact contact)
        {
            if (contact == null || string.IsNullOrWhiteSpace(contact.Id))
            {
                return false;
            }

            Ped player = Game.Player?.Character;
            if (player == null || !player.Exists() || player.IsDead)
            {
                return false;
            }

            // 1. Check if this saved contact is already active in the world
            foreach (KeyValuePair<int, string> entry in _contactIdByPedHandle)
            {
                if (!string.Equals(entry.Value, contact.Id, StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }

                Ped existing = Entity.FromHandle(entry.Key) as Ped;
                if (existing != null && existing.Exists() && !existing.IsDead)
                {
                    float dist = Vector3.Distance(existing.Position, player.Position);
                    if (dist > 120f)
                    {
                        Vector3 approachPos = FindNaturalApproachSpawnPos(player);
                        existing.Position = approachPos;
                    }

                    _meetupPedHandles.Add(existing.Handle);
                    SyncPhoneHistoryToWorldPed(contact.Id, existing.Handle);
                    RegisterApproachingContact(contact, existing);
                    EvoVNatives.TaskFollowNavMeshToCoord(existing.Handle, player.Position.X, player.Position.Y, player.Position.Z, 2.2f, -1);
                    return true;
                }
            }

            // 2. Spawn the contact ped naturally out of immediate sight (65-90m away) and walk/jog toward player
            try
            {
                Vector3 spawnPos = FindNaturalApproachSpawnPos(player);

                Model model = contact.ModelHash != 0
                    ? new Model((int)contact.ModelHash)
                    : new Model(contact.IsFemale ? PedHash.Business01AFY : PedHash.Business01AMY);
                if (!model.IsValid)
                {
                    model = new Model(contact.IsFemale ? PedHash.Business01AFY : PedHash.Business01AMY);
                }

                if (!model.IsLoaded)
                {
                    model.Request(1000);
                }

                if (!model.IsLoaded)
                {
                    return false;
                }

                int pedType = contact.IsFemale ? 5 : 4;
                int pedHandle = EvoVNatives.CreatePed(pedType, unchecked((uint)model.Hash), spawnPos.X, spawnPos.Y, spawnPos.Z, player.Heading + 180f);
                model.MarkAsNoLongerNeeded();
                Ped spawned = pedHandle != 0 ? Entity.FromHandle(pedHandle) as Ped : null;
                if (spawned == null || !spawned.Exists())
                {
                    return false;
                }

                NpcArchetype arch = (NpcArchetype)Math.Max(0, Math.Min(4, contact.Archetype));
                NpcPersonalityTrait trait = (NpcPersonalityTrait)Math.Max(0, Math.Min(3, contact.Personality));
                NpcIdentityProfile baseId = NpcInteractionEngine.ResolveIdentity(
                    spawned.Handle,
                    unchecked((uint)spawned.Model.Hash),
                    arch,
                    trait,
                    contact.IsFemale,
                    contact.ZoneCode);

                _customIdentityByPedHandle[spawned.Handle] = new NpcIdentityProfile(
                    string.IsNullOrWhiteSpace(contact.Name) ? baseId.Name : contact.Name,
                    string.IsNullOrWhiteSpace(contact.Occupation) ? baseId.Occupation : contact.Occupation,
                    baseId.SpeakingStyle,
                    baseId.Quirk);
                _trustByPedHandle[spawned.Handle] = contact.TrustScore;
                _affectionByPedHandle[spawned.Handle] = NpcRelationshipEvaluator.ClampAffection(contact.AffectionScore);
                _relationshipByPedHandle[spawned.Handle] = (NpcRelationshipStage)Math.Max(0, Math.Min(3, contact.RelationshipStage));
                if (contact.LastIntimacyMs > 0)
                {
                    _lastIntimacyMsByPedHandle[spawned.Handle] = contact.LastIntimacyMs;
                }
                _moodByPedHandle[spawned.Handle] = (NpcMood)Math.Max(0, Math.Min(5, contact.Mood));
                _memoryByPedHandle[spawned.Handle] = contact.MemorySummary ?? string.Empty;
                _contactIdByPedHandle[spawned.Handle] = contact.Id;

                Dictionary<string, int> restoredPocket = NpcInteractionEngine.DeserializePocketInventory(contact.InventorySnapshot);
                if (restoredPocket.Count == 0)
                {
                    restoredPocket = NpcInteractionEngine.GenerateInitialNpcInventory(spawned.Handle, unchecked((uint)spawned.Model.Hash), arch);
                }
                _npcInventoryByPedHandle[spawned.Handle] = restoredPocket;

                _meetupPedHandles.Add(spawned.Handle);
                SyncPhoneHistoryToWorldPed(contact.Id, spawned.Handle);
                RegisterApproachingContact(contact, spawned);
                EvoVNatives.TaskFollowNavMeshToCoord(spawned.Handle, player.Position.X, player.Position.Y, player.Position.Z, 2.2f, -1);
                return true;
            }
            catch (Exception ex)
            {
                _logger?.Error(ModuleName, $"TrySummonContact({contact.Id}) failed.", ex);
                return false;
            }
        }

        public Task<PhoneNpcReply> HandlePhoneCallChatAsync(PhoneNpcContact contact, string playerMessage)
        {
            if (contact != null && !string.IsNullOrWhiteSpace(contact.Id))
            {
                _pendingSpontaneousReplyContacts.Remove(contact.Id);
            }
            return SendRemoteContactChatAsync(contact, playerMessage, isSms: false);
        }

        public Task<PhoneNpcReply> HandlePhoneSmsAsync(PhoneNpcContact contact, string playerMessage)
        {
            if (contact != null && !string.IsNullOrWhiteSpace(contact.Id))
            {
                _pendingSpontaneousReplyContacts.Remove(contact.Id);
            }
            return SendRemoteContactChatAsync(contact, playerMessage, isSms: true);
        }

        private async Task<PhoneNpcReply> SendRemoteContactChatAsync(PhoneNpcContact contact, string playerMessage, bool isSms)
        {
            if (contact == null || string.IsNullOrWhiteSpace(contact.Id))
            {
                return new PhoneNpcReply("Maaf, sinyalnya kurang bagus.");
            }

            Ped player = Game.Player?.Character;
            NpcContextSnapshot snapshot = BuildContactSnapshot(contact, player);
            IReadOnlyList<NpcChatTurn> history = GetPhoneChatHistoryCopy(contact.Id);
            string channelPrefix = isSms ? "[Lewat SMS] " : "[Lewat Telepon] ";
            int roll = _rng.Next(0, 100);

            NpcAiChatResult result = await _aiClient.SendChatAsync(
                _config,
                snapshot,
                history,
                channelPrefix + (playerMessage ?? string.Empty).Trim(),
                roll).ConfigureAwait(false);

            NpcInteractionOutcome outcome = result.Outcome;
            string replyText = !string.IsNullOrWhiteSpace(outcome.ReplyText)
                ? outcome.ReplyText.Trim()
                : (isSms ? "Oke, sip! Kabarin lagi kalau ada apa-apa." : "Iya, dengar kok. Ada lagi yang mau dibahas?");

            AppendPhoneChatHistory(contact.Id, playerMessage, replyText);

            bool wantsToMeet = outcome.ResolvedAction == NpcCommandIntent.Follow;
            int? updatedMood = outcome.UpdatedMood.HasValue ? (int?)outcome.UpdatedMood.Value : null;
            return new PhoneNpcReply(replyText, wantsToMeet, outcome.TrustDelta, updatedMood, outcome.MemoryNote);
        }

        /// <summary>
        /// Applies the AI reply outcome to the saved phone contact and any matching active world ped.
        /// Must be called on the GTA V main thread (e.g. from PhoneModule poll methods).
        /// </summary>
        public void ApplyRemoteContactOutcome(string contactId, PhoneNpcReply reply)
        {
            if (string.IsNullOrWhiteSpace(contactId))
            {
                return;
            }

            PhoneNpcContact contact = _phoneService?.FindNpcContact(contactId);
            if (contact == null)
            {
                return;
            }

            if (reply.TrustDelta != 0)
            {
                contact.TrustScore = EvoVMath.ClampInt(contact.TrustScore + reply.TrustDelta, -100, 100);
            }

            if (reply.UpdatedMood.HasValue)
            {
                contact.Mood = EvoVMath.ClampInt(reply.UpdatedMood.Value, 0, 5);
            }

            if (!string.IsNullOrWhiteSpace(reply.MemoryNote))
            {
                contact.MemorySummary = reply.MemoryNote.Trim();
            }

            _phoneService.UpsertNpcContact(contact);
            SyncContactStateToActiveWorldPed(contact);
        }

        private NpcContextSnapshot BuildContactSnapshot(PhoneNpcContact contact, Ped player)
        {
            NpcArchetype arch = (NpcArchetype)Math.Max(0, Math.Min(4, contact.Archetype));
            NpcPersonalityTrait trait = (NpcPersonalityTrait)Math.Max(0, Math.Min(3, contact.Personality));
            NpcMood mood = (NpcMood)Math.Max(0, Math.Min(5, contact.Mood));

            string zoneCode = contact.ZoneCode ?? string.Empty;
            string streetName = string.Empty;
            if (player != null && player.Exists())
            {
                Vector3 pos = player.Position;
                if (string.IsNullOrWhiteSpace(zoneCode))
                {
                    zoneCode = EvoVNatives.GetNameOfZone(pos.X, pos.Y, pos.Z);
                }

                try
                {
                    streetName = World.GetStreetName(pos) ?? string.Empty;
                }
                catch
                {
                    streetName = string.Empty;
                }
            }

            string zoneName = NpcInteractionLabels.FormatZoneName(zoneCode);
            NpcIdentityProfile baseId = NpcInteractionEngine.ResolveIdentity(
                contact.Id.GetHashCode() & 0x7FFFFFFF,
                contact.ModelHash,
                arch,
                trait,
                contact.IsFemale,
                zoneCode);

            string weatherName = "CLEAR";
            try
            {
                weatherName = World.Weather.ToString();
            }
            catch
            {
                weatherName = "CLEAR";
            }

            int hour = 12;
            try
            {
                hour = EvoVNatives.GetClockHours();
            }
            catch
            {
                hour = 12;
            }

            return new NpcContextSnapshot
            {
                PedHandle = 0,
                ModelHash = contact.ModelHash,
                Archetype = arch,
                Personality = trait,
                IsFemale = contact.IsFemale,
                ZoneCode = zoneCode,
                ZoneDisplayName = zoneName,
                StreetName = streetName,
                WeatherName = weatherName,
                HourOfDay = hour,
                TrustScore = contact.TrustScore,
                RelationshipStage = (NpcRelationshipStage)Math.Max(0, Math.Min(3, contact.RelationshipStage)),
                AffectionScore = NpcRelationshipEvaluator.ClampAffection(contact.AffectionScore),
                Mood = mood,
                NpcName = string.IsNullOrWhiteSpace(contact.Name) ? baseId.Name : contact.Name,
                NpcOccupation = string.IsNullOrWhiteSpace(contact.Occupation) ? baseId.Occupation : contact.Occupation,
                NpcSpeakingStyle = baseId.SpeakingStyle,
                NpcQuirk = baseId.Quirk,
                NpcMemorySummary = contact.MemorySummary ?? string.Empty,
                IsSavedContact = true
            };
        }

        private IReadOnlyList<NpcChatTurn> GetPhoneChatHistoryCopy(string contactId)
        {
            if (string.IsNullOrWhiteSpace(contactId))
            {
                return Array.Empty<NpcChatTurn>();
            }

            lock (_phoneChatHistoryByContactId)
            {
                if (_phoneChatHistoryByContactId.TryGetValue(contactId, out List<NpcChatTurn> list) && list.Count > 0)
                {
                    return new List<NpcChatTurn>(list);
                }
            }

            return Array.Empty<NpcChatTurn>();
        }

        private void AppendPhoneChatHistory(string contactId, string playerText, string npcText)
        {
            if (string.IsNullOrWhiteSpace(contactId))
            {
                return;
            }

            lock (_phoneChatHistoryByContactId)
            {
                if (!_phoneChatHistoryByContactId.TryGetValue(contactId, out List<NpcChatTurn> list))
                {
                    list = new List<NpcChatTurn>(8);
                    _phoneChatHistoryByContactId[contactId] = list;
                }

                if (!string.IsNullOrWhiteSpace(playerText))
                {
                    list.Add(new NpcChatTurn(true, playerText.Trim()));
                }

                if (!string.IsNullOrWhiteSpace(npcText))
                {
                    list.Add(new NpcChatTurn(false, npcText.Trim()));
                }

                while (list.Count > 8)
                {
                    list.RemoveAt(0);
                }
            }
        }

        private void SyncContactStateToActiveWorldPed(PhoneNpcContact contact)
        {
            if (contact == null || string.IsNullOrWhiteSpace(contact.Id))
            {
                return;
            }

            foreach (KeyValuePair<int, string> entry in _contactIdByPedHandle)
            {
                if (string.Equals(entry.Value, contact.Id, StringComparison.OrdinalIgnoreCase))
                {
                    _trustByPedHandle[entry.Key] = contact.TrustScore;
                    _moodByPedHandle[entry.Key] = (NpcMood)Math.Max(0, Math.Min(5, contact.Mood));
                    _memoryByPedHandle[entry.Key] = contact.MemorySummary ?? string.Empty;
                    SyncPhoneHistoryToWorldPed(contact.Id, entry.Key);
                    break;
                }
            }
        }

        private void SyncPhoneHistoryToWorldPed(string contactId, int pedHandle)
        {
            if (string.IsNullOrWhiteSpace(contactId) || pedHandle == 0)
            {
                return;
            }

            IReadOnlyList<NpcChatTurn> phoneHistory = GetPhoneChatHistoryCopy(contactId);
            var pedList = new List<NpcChatTurn>(NpcAiChatEngine.MaxHistoryTurns + 2);
            if (phoneHistory.Count > 0)
            {
                int start = Math.Max(0, phoneHistory.Count - NpcAiChatEngine.MaxHistoryTurns);
                for (int i = start; i < phoneHistory.Count; i++)
                {
                    pedList.Add(phoneHistory[i]);
                }
            }
            else
            {
                pedList.Add(new NpcChatTurn(true, "Bisa ketemu di lokasiku sekarang?"));
                pedList.Add(new NpcChatTurn(false, "Siap, saya langsung jalan ke tempatmu sekarang."));
            }

            _chatHistoryByPed[pedHandle] = pedList;
        }

        private Vector3 FindNaturalApproachSpawnPos(Ped player)
        {
            Vector3 playerPos = player.Position;
            Vector3 forward = player.ForwardVector;
            if (forward.LengthSquared() < 0.01f)
            {
                forward = new Vector3(0f, 1f, 0f);
            }

            double baseHeadingRad = Math.Atan2(forward.Y, forward.X);

            // Prefer behind or to the side of player's view (100..260 degrees offset) at 65-90m
            for (int attempt = 0; attempt < 10; attempt++)
            {
                double offsetDeg = attempt < 7
                    ? 100.0 + _rng.NextDouble() * 160.0
                    : _rng.NextDouble() * 360.0;
                double angle = baseHeadingRad + offsetDeg * (Math.PI / 180.0);
                float dist = attempt < 7
                    ? 65f + (float)_rng.NextDouble() * 25f
                    : 50f + (float)_rng.NextDouble() * 25f;

                Vector3 candidate = new Vector3(
                    playerPos.X + (float)Math.Cos(angle) * dist,
                    playerPos.Y + (float)Math.Sin(angle) * dist,
                    playerPos.Z);

                if (EvoVNatives.TryGetSafeCoordForPed(candidate.X, candidate.Y, candidate.Z, out Vector3 safePos))
                {
                    float actualDist = Vector3.Distance(safePos, playerPos);
                    if (actualDist >= 40f && actualDist <= 125f)
                    {
                        return safePos;
                    }
                }
            }

            Vector3 fallback = playerPos - forward * 70f;
            return EvoVNatives.TryGetSafeCoordForPed(fallback.X, fallback.Y, fallback.Z, out Vector3 safeFallback)
                ? safeFallback
                : fallback;
        }

        private void RegisterApproachingContact(PhoneNpcContact contact, Ped ped)
        {
            for (int i = _approachingContacts.Count - 1; i >= 0; i--)
            {
                if (string.Equals(_approachingContacts[i].ContactId, contact.Id, StringComparison.OrdinalIgnoreCase))
                {
                    CleanupApproachBlip(_approachingContacts[i]);
                    _approachingContacts.RemoveAt(i);
                }
            }

            Blip blip = null;
            try
            {
                blip = ped.AddBlip();
                if (blip != null && blip.Exists())
                {
                    blip.Color = BlipColor.Green;
                    blip.Scale = 0.78f;
                    blip.Name = string.IsNullOrWhiteSpace(contact.Name) ? "Kontak OTW" : contact.Name + " (OTW)";
                }
            }
            catch
            {
                blip = null;
            }

            _approachingContacts.Add(new ApproachingContactRecord
            {
                ContactId = contact.Id,
                ContactName = string.IsNullOrWhiteSpace(contact.Name) ? "Kontak" : contact.Name,
                Ped = ped,
                Blip = blip,
                StartedMs = _lastNowMs,
                LastOrderRefreshMs = _lastNowMs
            });
        }

        private void UpdateApproachingContacts(Ped player, long nowMs)
        {
            for (int i = _approachingContacts.Count - 1; i >= 0; i--)
            {
                ApproachingContactRecord rec = _approachingContacts[i];
                if (rec.Ped == null || !rec.Ped.Exists() || rec.Ped.IsDead || nowMs - rec.StartedMs > 180_000L)
                {
                    CleanupApproachBlip(rec);
                    _approachingContacts.RemoveAt(i);
                    continue;
                }

                float dist = Vector3.Distance(rec.Ped.Position, player.Position);
                if (dist <= 8.5f)
                {
                    CleanupApproachBlip(rec);
                    _approachingContacts.RemoveAt(i);

                    NpcContextSnapshot snap = BuildContextSnapshot(rec.Ped, player);
                    if (_companions.Count < NpcInteractionEngine.MaxActiveCompanions)
                    {
                        EnrollOrUpdateCompanion(rec.Ped, snap, NpcCompanionMode.Following);
                        IssueFollowOrder(rec.Ped, player, Math.Max(0, _companions.Count - 1));
                    }
                    else
                    {
                        EvoVNatives.TaskTurnPedToFaceEntity(rec.Ped.Handle, player.Handle, 4000);
                    }

                    GTA.UI.Notification.PostTicker($"~g~{rec.ContactName}~s~ sudah sampai di lokasimu.", false);
                    continue;
                }

                if (nowMs - rec.LastOrderRefreshMs >= 4500L)
                {
                    rec.LastOrderRefreshMs = nowMs;
                    EvoVNatives.TaskFollowNavMeshToCoord(rec.Ped.Handle, player.Position.X, player.Position.Y, player.Position.Z, 2.2f, -1);
                }
            }
        }

        private static void CleanupApproachBlip(ApproachingContactRecord rec)
        {
            if (rec?.Blip != null)
            {
                try
                {
                    if (rec.Blip.Exists())
                    {
                        rec.Blip.Delete();
                    }
                }
                catch
                {
                    // Ignore blip cleanup errors.
                }

                rec.Blip = null;
            }
        }

        private void UpdateSpontaneousAmbientSms(Ped player, long nowMs)
        {
            if (_phoneService == null || !_phoneService.HasPhone || _phoneService.State.Settings.AirplaneMode)
            {
                return;
            }

            if (_nextAmbientSmsMs <= 0)
            {
                // First spontaneous SMS after 3-4 minutes in sandbox
                _nextAmbientSmsMs = nowMs + 180_000L + _rng.Next(0, 60_000);
                return;
            }

            if (nowMs < _nextAmbientSmsMs)
            {
                return;
            }

            // Next check in 10-12 minutes
            _nextAmbientSmsMs = nowMs + 600_000L + _rng.Next(0, 120_000);

            IReadOnlyList<PhoneNpcContact> contacts = _phoneService.Contacts;
            if (contacts == null || contacts.Count == 0)
            {
                return;
            }

            var eligible = new List<PhoneNpcContact>();
            for (int i = 0; i < contacts.Count; i++)
            {
                PhoneNpcContact c = contacts[i];
                if (c != null &&
                    c.TrustScore >= 25 &&
                    !_pendingSpontaneousReplyContacts.Contains(c.Id) &&
                    !_phoneService.State.HasUnreadMessageFromContact(c.Id))
                {
                    eligible.Add(c);
                }
            }

            if (eligible.Count == 0)
            {
                return;
            }

            PhoneNpcContact picked = eligible[_rng.Next(0, eligible.Count)];
            if (eligible.Count > 1 && string.Equals(picked.Id, _lastAmbientSmsContactId, StringComparison.OrdinalIgnoreCase))
            {
                picked = eligible[(eligible.IndexOf(picked) + 1) % eligible.Count];
            }

            _lastAmbientSmsContactId = picked.Id;

            string zoneCode = !string.IsNullOrWhiteSpace(picked.ZoneCode)
                ? picked.ZoneCode
                : EvoVNatives.GetNameOfZone(player.Position.X, player.Position.Y, player.Position.Z);
            string zoneName = NpcInteractionLabels.FormatZoneName(zoneCode);
            string weatherName = "CLEAR";
            try
            {
                weatherName = World.Weather.ToString();
            }
            catch
            {
                weatherName = "CLEAR";
            }

            int hour = EvoVNatives.GetClockHours();
            string body = NpcInteractionEngine.GenerateSpontaneousContactSms(
                picked.Name,
                picked.Occupation,
                zoneName,
                weatherName,
                hour,
                picked.TrustScore,
                picked.MemorySummary,
                _rng.Next(0, 100));

            _pendingSpontaneousReplyContacts.Add(picked.Id);
            _phoneService.PushMessage(picked.Name, body, contactId: picked.Id);
        }

        private bool SavePedAsPhoneContact(Ped target, NpcContextSnapshot snapshot, bool pushWelcomeSms)
        {
            if (_phoneService == null || target == null || !target.Exists() || snapshot == null)
            {
                return false;
            }

            if (!_contactIdByPedHandle.TryGetValue(target.Handle, out string contactId) || string.IsNullOrWhiteSpace(contactId))
            {
                string safeName = string.IsNullOrWhiteSpace(snapshot.NpcName) ? "npc" : snapshot.NpcName.ToLowerInvariant();
                contactId = "npc_" + safeName + "_" + (snapshot.ModelHash % 100000u).ToString(System.Globalization.CultureInfo.InvariantCulture);
                _contactIdByPedHandle[target.Handle] = contactId;
            }

            PhoneNpcContact existing = _phoneService.FindNpcContact(contactId);
            string phoneNumber = existing != null && !string.IsNullOrWhiteSpace(existing.PhoneNumber)
                ? existing.PhoneNumber
                : NpcInteractionEngine.GeneratePhoneNumber(target.Handle, snapshot.ModelHash);

            int trust = _trustByPedHandle.TryGetValue(target.Handle, out int t) ? t : snapshot.TrustScore;
            NpcMood mood = _moodByPedHandle.TryGetValue(target.Handle, out NpcMood m) ? m : snapshot.Mood;
            string memory = _memoryByPedHandle.TryGetValue(target.Handle, out string mem) ? mem : snapshot.NpcMemorySummary;
            Dictionary<string, int> pocket = GetOrInitNpcInventory(target.Handle, snapshot.ModelHash, snapshot.Archetype);

            var contact = new PhoneNpcContact
            {
                Id = contactId,
                Name = string.IsNullOrWhiteSpace(snapshot.NpcName) ? "Warga" : snapshot.NpcName,
                Occupation = string.IsNullOrWhiteSpace(snapshot.NpcOccupation)
                    ? NpcInteractionLabels.ArchetypeName(snapshot.Archetype)
                    : snapshot.NpcOccupation,
                PhoneNumber = phoneNumber,
                ModelHash = snapshot.ModelHash,
                Archetype = (int)snapshot.Archetype,
                Personality = (int)snapshot.Personality,
                IsFemale = snapshot.IsFemale,
                ZoneCode = snapshot.ZoneCode ?? string.Empty,
                TrustScore = trust,
                Mood = (int)mood,
                MemorySummary = memory ?? string.Empty,
                InventorySnapshot = NpcInteractionEngine.SerializePocketInventory(pocket),
                RelationshipStage = (int)GetPedRelationshipStage(target.Handle),
                AffectionScore = GetPedAffectionScore(target.Handle),
                LastIntimacyMs = GetPedLastIntimacyMs(target.Handle)
            };

            bool ok = _phoneService.UpsertNpcContact(contact);
            if (ok && pushWelcomeSms)
            {
                _phoneService.PushMessage(
                    contact.Name,
                    $"Nomor saya {contact.PhoneNumber} sudah tersimpan. Telepon atau SMS lewat Kontak kapan saja!",
                    contactId: contact.Id);
            }

            return ok;
        }

    }
}
