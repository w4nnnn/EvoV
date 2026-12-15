using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.Serialization;
using EvoV.Diagnostics;
using EvoV.Persistence;

namespace EvoV.Inventory
{
    /// <summary>
    /// Root document for the on-disk item catalog file.
    /// </summary>
    [DataContract]
    public class ItemDefCatalogFile
    {
        [DataMember]
        public List<ItemDef> Items { get; set; } = new List<ItemDef>();
    }

    /// <summary>
    /// Loads the item catalog from <c>scripts/EvoV/inventory/items.json</c> and serves
    /// <see cref="ItemDef"/> lookups by name. Falls back to a built-in default set when the
    /// file is missing or corrupt. Unknown definition names are skipped with a log entry.
    /// </summary>
    public sealed class ItemDefCatalog
    {
        private const string ComponentName = "ItemDefCatalog";
        private const string CatalogSubPath = "inventory/items.json";

        private readonly Dictionary<string, ItemDef> _defs =
            new Dictionary<string, ItemDef>(StringComparer.OrdinalIgnoreCase);

        private readonly EvoVLogger _logger;
        private readonly string _catalogPath;

        public ItemDefCatalog(string storageRoot, EvoVLogger logger = null)
        {
            _logger = logger;
            string root = string.IsNullOrWhiteSpace(storageRoot) ? "scripts/EvoV" : storageRoot;
            _catalogPath = Path.Combine(root, CatalogSubPath.Replace('/', Path.DirectorySeparatorChar));
        }

        /// <summary>
        /// Path of the catalog file this instance loads (exposed for diagnostics/tests).
        /// </summary>
        public string CatalogPath => _catalogPath;

        public int Count => _defs.Count;

        /// <summary>
        /// Loads the catalog. Returns true when at least one definition is available
        /// (from file or built-in fallback).
        /// </summary>
        public bool Load()
        {
            _defs.Clear();

            List<ItemDef> loaded = TryLoadFromFile();
            if (loaded == null || loaded.Count == 0)
            {
                loaded = CreateDefaultDefs();
                if (loaded.Count > 0)
                {
                    _logger?.Warn(
                        ComponentName,
                        $"Item catalog missing or empty at '{_catalogPath}'; using built-in default definitions ({loaded.Count}).");
                    WriteDefaultCatalogFile(loaded);
                }
            }

            int skipped = 0;
            for (int i = 0; i < loaded.Count; i++)
            {
                ItemDef def = loaded[i];
                if (def == null || string.IsNullOrWhiteSpace(def.Name))
                {
                    skipped++;
                    continue;
                }

                string key = def.Name.Trim();
                if (_defs.ContainsKey(key))
                {
                    skipped++;
                    _logger?.Warn(ComponentName, $"Duplicate item definition '{key}' skipped.");
                    continue;
                }

                NormalizeDef(def);
                _defs.Add(key, def);
            }

            if (skipped > 0)
            {
                _logger?.Warn(ComponentName, $"{skipped} item definition(s) skipped while loading catalog.");
            }

            return _defs.Count > 0;
        }

        public bool TryGet(string name, out ItemDef def)
        {
            def = null;
            if (string.IsNullOrWhiteSpace(name))
            {
                return false;
            }

            return _defs.TryGetValue(name.Trim(), out def) && def != null;
        }

        public IReadOnlyList<ItemDef> GetAll()
        {
            return _defs.Values.ToList();
        }

        private List<ItemDef> TryLoadFromFile()
        {
            if (!File.Exists(_catalogPath))
            {
                return null;
            }

            ItemDefCatalogFile file = AtomicFileStorage.TryLoadJson<ItemDefCatalogFile>(
                _catalogPath, _logger, ComponentName, out _);
            if (file == null)
            {
                return null;
            }

            return file.Items;
        }

        /// <summary>
        /// Seeds the catalog file on first run so server owners can edit it, following the
        /// ConfigStore create-default-on-first-load pattern.
        /// </summary>
        private void WriteDefaultCatalogFile(List<ItemDef> defaults)
        {
            try
            {
                AtomicFileStorage.WriteFileAtomic(
                    _catalogPath,
                    JsonCodec.Serialize(new ItemDefCatalogFile { Items = defaults }));
                _logger?.Info(ComponentName, "Seeded default item catalog at " + _catalogPath);
            }
            catch (Exception ex)
            {
                _logger?.Warn(ComponentName, "Failed to seed default item catalog: " + ex.Message);
            }
        }

        private static void NormalizeDef(ItemDef def)
        {
            def.Name = def.Name.Trim();
            if (string.IsNullOrWhiteSpace(def.Label))
            {
                def.Label = def.Name;
            }

            if (string.IsNullOrWhiteSpace(def.Type))
            {
                def.Type = ItemDef.TypeItem;
            }

            if (def.WeightGrams < 0f)
            {
                def.WeightGrams = 0f;
            }

            if (def.MaxStack < 0)
            {
                def.MaxStack = 0;
            }
        }

        /// <summary>
        /// Built-in fallback definitions mirroring the qb-inventory starter items:
        /// weapons are unique non-stackable, ammo and consumables stack, weight in grams.
        /// </summary>
        private static List<ItemDef> CreateDefaultDefs()
        {
            return new List<ItemDef>
            {
                new ItemDef { Name = "pistol", Label = "Pistol", Description = "Standard 9mm sidearm.", WeightGrams = 1100f, Type = ItemDef.TypeWeapon, Unique = true, Useable = true, MaxStack = 1, WeaponHash = 0x1EC9A65F },
                new ItemDef { Name = "combatpistol", Label = "Combat Pistol", Description = "Heavy duty service pistol.", WeightGrams = 1250f, Type = ItemDef.TypeWeapon, Unique = true, Useable = true, MaxStack = 1, WeaponHash = 0x5EF9FEC4 },
                new ItemDef { Name = "microsmg", Label = "Micro SMG", Description = "Compact fully automatic SMG.", WeightGrams = 2800f, Type = ItemDef.TypeWeapon, Unique = true, Useable = true, MaxStack = 1, WeaponHash = 0x1352707F },
                new ItemDef { Name = "carbine", Label = "Carbine Rifle", Description = "Assault rifle with high stopping power.", WeightGrams = 3400f, Type = ItemDef.TypeWeapon, Unique = true, Useable = true, MaxStack = 1, WeaponHash = 0x83BF0278 },
                new ItemDef { Name = "pumpshotgun", Label = "Pump Shotgun", Description = "12 gauge pump-action shotgun.", WeightGrams = 3200f, Type = ItemDef.TypeWeapon, Unique = true, Useable = true, MaxStack = 1, WeaponHash = 0x1D073A89 },
                new ItemDef { Name = "ammo_pistol", Label = "Pistol Ammo", Description = "Box of 9mm rounds.", WeightGrams = 8f, Type = ItemDef.TypeAmmo, Unique = false, Useable = false, MaxStack = 0 },
                new ItemDef { Name = "ammo_rifle", Label = "Rifle Ammo", Description = "Box of rifle cartridges.", WeightGrams = 12f, Type = ItemDef.TypeAmmo, Unique = false, Useable = false, MaxStack = 0 },
                new ItemDef { Name = "water", Label = "Bottled Water", Description = "Restores a bit of health.", WeightGrams = 500f, Type = ItemDef.TypeConsumable, Unique = false, Useable = true, MaxStack = 0, HealAmount = 10 },
                new ItemDef { Name = "sandwich", Label = "Sandwich", Description = "Restores health.", WeightGrams = 250f, Type = ItemDef.TypeConsumable, Unique = false, Useable = true, MaxStack = 0, HealAmount = 15 },
                new ItemDef { Name = "bandage", Label = "Bandage", Description = "Stops bleeding and restores health.", WeightGrams = 60f, Type = ItemDef.TypeConsumable, Unique = false, Useable = true, MaxStack = 0, HealAmount = 25 },
                new ItemDef { Name = "armor", Label = "Body Armor", Description = "Restores armor plating.", WeightGrams = 4200f, Type = ItemDef.TypeConsumable, Unique = false, Useable = true, MaxStack = 0, ArmorAmount = 50 },
                new ItemDef { Name = "medkit", Label = "Medkit", Description = "Field trauma kit; restores 100 health.", WeightGrams = 2000f, Type = ItemDef.TypeConsumable, Unique = false, Useable = true, MaxStack = 0, HealAmount = 100 },
                new ItemDef { Name = "firstaid", Label = "First Aid Kit", Description = "Basic first aid supplies; restores 50 health.", WeightGrams = 800f, Type = ItemDef.TypeConsumable, Unique = false, Useable = true, MaxStack = 0, HealAmount = 50 },
                new ItemDef { Name = "cola", Label = "eCola", Description = "Fizzy sugar rush; restores 5 health.", WeightGrams = 350f, Type = ItemDef.TypeConsumable, Unique = false, Useable = true, MaxStack = 0, HealAmount = 5 },
                new ItemDef { Name = "coffee", Label = "Coffee", Description = "Hot black coffee; restores 10 health.", WeightGrams = 250f, Type = ItemDef.TypeConsumable, Unique = false, Useable = true, MaxStack = 0, HealAmount = 10 },
                new ItemDef { Name = "snack_candy", Label = "Candy Bar", Description = "Quick sweet snack; restores 3 health.", WeightGrams = 60f, Type = ItemDef.TypeConsumable, Unique = false, Useable = true, MaxStack = 0, HealAmount = 3 },
                new ItemDef { Name = "armor_heavy", Label = "Heavy Armor", Description = "Reinforced ballistic plating; restores 100 armor.", WeightGrams = 6000f, Type = ItemDef.TypeConsumable, Unique = false, Useable = true, MaxStack = 0, ArmorAmount = 100 },
                new ItemDef { Name = "lockpick", Label = "Lockpick", Description = "Bendy tool for stubborn locks.", WeightGrams = 30f, Type = ItemDef.TypeItem, Unique = false, Useable = false, MaxStack = 0 },
                new ItemDef { Name = "radio", Label = "Handheld Radio", Description = "Long range two-way radio.", WeightGrams = 350f, Type = ItemDef.TypeItem, Unique = false, Useable = false, MaxStack = 0 }
            };
        }
    }
}
