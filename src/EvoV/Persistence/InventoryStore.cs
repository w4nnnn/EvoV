using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.Serialization;
using EvoV.Diagnostics;
using EvoV.Inventory;

namespace EvoV.Persistence
{
    /// <summary>
    /// Per-profile inventory persistence: <c>characters/&lt;profileId&gt;.inventory.json</c>,
    /// atomic writes, and corrupt-file quarantine fallback to an empty inventory
    /// (same pattern as <see cref="ProfileStore"/>).
    /// </summary>
    public sealed class InventoryStore
    {
        private const string ComponentName = "InventoryStore";
        private const string FileSuffix = ".inventory.json";

        private readonly string _profilesDir;
        private readonly EvoVLogger _logger;
        private readonly HashSet<string> _readFailedPaths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        public InventoryStore(string profilesDir, EvoVLogger logger = null)
        {
            if (string.IsNullOrWhiteSpace(profilesDir))
            {
                throw new ArgumentException("Profiles directory cannot be empty.", nameof(profilesDir));
            }

            _profilesDir = profilesDir;
            _logger = logger;
        }

        /// <summary>
        /// Loads the inventory bound to a profile. Returns an empty inventory when no
        /// file exists or the file is corrupt (corrupt files are quarantined).
        /// </summary>
        public InventoryData Load(string profileId)
        {
            string path = GetInventoryPath(profileId);
            if (path == null)
            {
                return new InventoryData();
            }

            InventoryFile file = AtomicFileStorage.TryLoadJson<InventoryFile>(
                path, _logger, ComponentName, out bool wasCorrupt, out bool readFailed);
            if (readFailed)
            {
                _readFailedPaths.Add(path);
                _logger?.Warn(ComponentName, $"Read failed for inventory '{path}'; blocking future saves until a clean load to prevent overwriting valid data.");
                return new InventoryData();
            }

            _readFailedPaths.Remove(path);
            if (file == null)
            {
                if (!wasCorrupt && File.Exists(path))
                {
                    _logger?.Warn(ComponentName, $"Inventory file '{path}' deserialized to null; using empty inventory.");
                }

                return new InventoryData();
            }

            return ToData(file);
        }

        /// <summary>
        /// Atomically persists the inventory for a profile.
        /// </summary>
        public void Save(string profileId, InventoryData inventory)
        {
            if (string.IsNullOrWhiteSpace(profileId))
            {
                throw new ArgumentException("Profile id cannot be empty.", nameof(profileId));
            }

            if (inventory == null)
            {
                throw new ArgumentNullException(nameof(inventory));
            }

            string path = GetInventoryPath(profileId);
            if (path == null)
            {
                return;
            }

            if (_readFailedPaths.Contains(path))
            {
                _logger?.Warn(ComponentName, $"Skipping save for inventory '{path}' because the last load failed transiently.");
                return;
            }

            Directory.CreateDirectory(_profilesDir);
            string json = JsonCodec.Serialize(ToFile(inventory));
            AtomicFileStorage.WriteFileAtomic(path, json);
        }

        /// <summary>
        /// Deletes the inventory file for a profile. Returns true when a file was removed.
        /// </summary>
        public bool Delete(string profileId)
        {
            string path = GetInventoryPath(profileId);
            if (path == null)
            {
                return false;
            }

            _readFailedPaths.Remove(path);
            if (!File.Exists(path))
            {
                return false;
            }

            File.Delete(path);
            return true;
        }

        private string GetInventoryPath(string profileId)
        {
            string safeId = ProfileStore.SanitizeProfileId(profileId);
            if (string.IsNullOrWhiteSpace(safeId))
            {
                return null;
            }

            return Path.Combine(_profilesDir, safeId + FileSuffix);
        }

        private static InventoryFile ToFile(InventoryData inventory)
        {
            var file = new InventoryFile();
            if (inventory?.Items == null)
            {
                return file;
            }

            for (int i = 0; i < inventory.Items.Count; i++)
            {
                InventoryItem item = inventory.Items[i];
                if (item == null || string.IsNullOrEmpty(item.DefName))
                {
                    continue;
                }

                file.Items.Add(new InventoryItem
                {
                    DefName = item.DefName,
                    Slot = item.Slot,
                    Amount = item.Amount,
                    Serial = item.Serial ?? string.Empty,
                    Ammo = item.Ammo
                });
            }

            if (inventory.HasExplicitHotbar)
            {
                file.HotbarSlots = new int[InventoryData.HotbarSize];
                Array.Copy(inventory.HotbarSlots, file.HotbarSlots, InventoryData.HotbarSize);
            }

            return file;
        }

        private static InventoryData ToData(InventoryFile file)
        {
            var data = new InventoryData();
            if (file?.Items == null)
            {
                return data;
            }

            for (int i = 0; i < file.Items.Count; i++)
            {
                InventoryItem item = file.Items[i];
                if (item == null || string.IsNullOrWhiteSpace(item.DefName))
                {
                    continue;
                }

                data.Items.Add(new InventoryItem
                {
                    DefName = item.DefName.Trim(),
                    Slot = item.Slot,
                    Amount = item.Amount,
                    Serial = item.Serial ?? string.Empty,
                    Ammo = item.Ammo
                });
            }

            data.Items.Sort((a, b) => a.Slot.CompareTo(b.Slot));

            if (file.HotbarSlots != null && file.HotbarSlots.Length > 0)
            {
                data.ClearHotbarBindings(markExplicit: true);
                int count = Math.Min(InventoryData.HotbarSize, file.HotbarSlots.Length);
                for (int i = 0; i < count; i++)
                {
                    int slot = file.HotbarSlots[i];
                    data.HotbarSlots[i] = slot >= 0 && data.GetSlot(slot) != null ? slot : -1;
                }
            }

            return data;
        }
    }

    /// <summary>
    /// Root document for the on-disk inventory file.
    /// </summary>
    [DataContract]
    public class InventoryFile
    {
        [DataMember]
        public System.Collections.Generic.List<InventoryItem> Items { get; set; } =
            new System.Collections.Generic.List<InventoryItem>();

        [DataMember(EmitDefaultValue = false)]
        public int[] HotbarSlots { get; set; }
    }
}
