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
        /// Built-in fallback definitions mirroring <c>items.json</c> (39 items, 1:1 with
        /// <c>icons/*.png</c>): weapons are unique non-stackable, ammo and consumables stack,
        /// weight in grams.
        /// </summary>
        private static List<ItemDef> CreateDefaultDefs()
        {
            return new List<ItemDef>
            {
                // Weapons (12)
                new ItemDef { Name = "pistol", Label = "Pistol", Description = "Standard 9mm sidearm.", WeightGrams = 1100f, Type = ItemDef.TypeWeapon, Unique = true, Useable = true, MaxStack = 1, WeaponHash = 0x1B06D571, IconName = "weapon_pistol" },
                new ItemDef { Name = "microsmg", Label = "Micro SMG", Description = "Compact fully automatic SMG.", WeightGrams = 2800f, Type = ItemDef.TypeWeapon, Unique = true, Useable = true, MaxStack = 1, WeaponHash = 0x13532244, IconName = "weapon_microsmg" },
                new ItemDef { Name = "carbine", Label = "Carbine Rifle", Description = "Assault rifle with high stopping power.", WeightGrams = 3400f, Type = ItemDef.TypeWeapon, Unique = true, Useable = true, MaxStack = 1, WeaponHash = 0x83BF0278, IconName = "weapon_carbinerifle" },
                new ItemDef { Name = "pumpshotgun", Label = "Pump Shotgun", Description = "12 gauge pump-action shotgun.", WeightGrams = 3200f, Type = ItemDef.TypeWeapon, Unique = true, Useable = true, MaxStack = 1, WeaponHash = 0x1D073A89, IconName = "weapon_pumpshotgun" },
                new ItemDef { Name = "assaultrifle", Label = "Assault Rifle", Description = "Reliable 7.62mm automatic assault rifle.", WeightGrams = 3800f, Type = ItemDef.TypeWeapon, Unique = true, Useable = true, MaxStack = 1, WeaponHash = 0xBFEFFF6D, IconName = "weapon_assaultrifle" },
                new ItemDef { Name = "smg", Label = "SMG", Description = "Versatile tactical submachine gun.", WeightGrams = 2900f, Type = ItemDef.TypeWeapon, Unique = true, Useable = true, MaxStack = 1, WeaponHash = 0x2BE6766B, IconName = "weapon_smg" },
                new ItemDef { Name = "sniperrifle", Label = "Sniper Rifle", Description = "High-powered bolt-action precision rifle.", WeightGrams = 5500f, Type = ItemDef.TypeWeapon, Unique = true, Useable = true, MaxStack = 1, WeaponHash = 0x05FC3C11, IconName = "weapon_sniperrifle" },
                new ItemDef { Name = "stungun", Label = "Stun Gun", Description = "Non-lethal electroshock incapacitator.", WeightGrams = 800f, Type = ItemDef.TypeWeapon, Unique = true, Useable = true, MaxStack = 1, WeaponHash = 0x3656C8C1, IconName = "weapon_stungun" },
                new ItemDef { Name = "knife", Label = "Knife", Description = "Sharp carbon-steel combat blade.", WeightGrams = 300f, Type = ItemDef.TypeWeapon, Unique = true, Useable = true, MaxStack = 1, WeaponHash = 0x99B507EA, IconName = "weapon_knife" },
                new ItemDef { Name = "bat", Label = "Baseball Bat", Description = "Heavy aluminum baseball bat.", WeightGrams = 1100f, Type = ItemDef.TypeWeapon, Unique = true, Useable = true, MaxStack = 1, WeaponHash = 0x958A4A8F, IconName = "weapon_bat" },
                new ItemDef { Name = "crowbar", Label = "Crowbar", Description = "Heavy forged steel pry bar.", WeightGrams = 1600f, Type = ItemDef.TypeWeapon, Unique = true, Useable = true, MaxStack = 1, WeaponHash = 0x84BD7BFD, IconName = "weapon_crowbar" },
                new ItemDef { Name = "flashlight", Label = "Flashlight", Description = "Heavy-duty tactical flashlight.", WeightGrams = 450f, Type = ItemDef.TypeWeapon, Unique = true, Useable = true, MaxStack = 1, WeaponHash = 0x8BB05FD7, IconName = "weapon_flashlight" },

                // Ammo (4)
                new ItemDef { Name = "ammo_pistol", Label = "Pistol Ammo", Description = "Box of 9mm rounds.", WeightGrams = 8f, Type = ItemDef.TypeAmmo, Unique = false, Useable = false, MaxStack = 0, IconName = "ammo_pistol" },
                new ItemDef { Name = "ammo_rifle", Label = "Rifle Ammo", Description = "Box of rifle cartridges.", WeightGrams = 12f, Type = ItemDef.TypeAmmo, Unique = false, Useable = false, MaxStack = 0, IconName = "ammo_rifle" },
                new ItemDef { Name = "ammo_shotgun", Label = "Shotgun Ammo", Description = "Box of 12 gauge buckshot shells.", WeightGrams = 20f, Type = ItemDef.TypeAmmo, Unique = false, Useable = false, MaxStack = 0, IconName = "ammo_shotgun" },
                new ItemDef { Name = "ammo_smg", Label = "SMG Ammo", Description = "Box of submachine gun rounds.", WeightGrams = 9f, Type = ItemDef.TypeAmmo, Unique = false, Useable = false, MaxStack = 0, IconName = "ammo_smg" },

                // Consumables (9)
                new ItemDef { Name = "water", Label = "Bottled Water", Description = "Restores thirst and a bit of energy.", WeightGrams = 500f, Type = ItemDef.TypeConsumable, Unique = false, Useable = true, MaxStack = 0, ThirstAmount = 45, EnergyAmount = 5, IconName = "water" },
                new ItemDef { Name = "bandage", Label = "Bandage", Description = "Stops bleeding and restores health.", WeightGrams = 60f, Type = ItemDef.TypeConsumable, Unique = false, Useable = true, MaxStack = 0, HealAmount = 25, IconName = "bandage" },
                new ItemDef { Name = "armor", Label = "Body Armor", Description = "Restores armor plating.", WeightGrams = 4200f, Type = ItemDef.TypeConsumable, Unique = false, Useable = true, MaxStack = 0, ArmorAmount = 50, IconName = "armor" },
                new ItemDef { Name = "medkit", Label = "Medkit", Description = "Field trauma kit; restores 100 health.", WeightGrams = 2000f, Type = ItemDef.TypeConsumable, Unique = false, Useable = true, MaxStack = 0, HealAmount = 100, IconName = "medkit" },
                new ItemDef { Name = "coffee", Label = "Coffee", Description = "Hot black coffee; boosts energy and hydration.", WeightGrams = 250f, Type = ItemDef.TypeConsumable, Unique = false, Useable = true, MaxStack = 0, ThirstAmount = 20, EnergyAmount = 30, IconName = "coffee" },
                new ItemDef { Name = "burger", Label = "Burger", Description = "Hearty grilled burger; satisfies hunger and restores a bit of energy.", WeightGrams = 300f, Type = ItemDef.TypeConsumable, Unique = false, Useable = true, MaxStack = 0, HungerAmount = 45, EnergyAmount = 5, IconName = "burger" },
                new ItemDef { Name = "energy_drink", Label = "Energy Drink", Description = "Caffeinated energy boost; restores energy and thirst.", WeightGrams = 350f, Type = ItemDef.TypeConsumable, Unique = false, Useable = true, MaxStack = 0, ThirstAmount = 25, EnergyAmount = 45, IconName = "energy_drink" },
                new ItemDef { Name = "painkillers", Label = "Painkillers", Description = "Strong analgesics; restores 35 health.", WeightGrams = 80f, Type = ItemDef.TypeConsumable, Unique = false, Useable = true, MaxStack = 0, HealAmount = 35, IconName = "painkillers" },
                new ItemDef { Name = "snack", Label = "Snack", Description = "Packaged savory snack; curbs hunger slightly.", WeightGrams = 100f, Type = ItemDef.TypeConsumable, Unique = false, Useable = true, MaxStack = 0, HungerAmount = 18, ThirstAmount = -5, IconName = "snack" },

                // Utility / Keys / Valuables (14)
                new ItemDef { Name = "lockpick", Label = "Lockpick", Description = "Bendy tool for stubborn locks.", WeightGrams = 30f, Type = ItemDef.TypeItem, Unique = false, Useable = false, MaxStack = 0, IconName = "lockpick" },
                new ItemDef { Name = "radio", Label = "Handheld Radio", Description = "Long range two-way radio.", WeightGrams = 350f, Type = ItemDef.TypeItem, Unique = false, Useable = false, MaxStack = 0, IconName = "radio" },
                new ItemDef { Name = "apartment_key", Label = "Apartment Key", Description = "Key for a residential apartment.", WeightGrams = 30f, Type = ItemDef.TypeItem, Unique = false, Useable = false, MaxStack = 0, IconName = "apartment_key" },
                new ItemDef { Name = "briefcase", Label = "Briefcase", Description = "Reinforced carry briefcase.", WeightGrams = 2500f, Type = ItemDef.TypeItem, Unique = false, Useable = false, MaxStack = 0, IconName = "briefcase" },
                new ItemDef { Name = "business_keycard", Label = "Business Keycard", Description = "Electronic access card for commercial premises.", WeightGrams = 15f, Type = ItemDef.TypeItem, Unique = false, Useable = false, MaxStack = 0, IconName = "business_keycard" },
                new ItemDef { Name = "car_key", Label = "Car Key", Description = "Key fob for a personal vehicle.", WeightGrams = 40f, Type = ItemDef.TypeItem, Unique = false, Useable = false, MaxStack = 0, IconName = "car_key" },
                new ItemDef { Name = "cargo_box", Label = "Cargo Box", Description = "Sealed transport crate.", WeightGrams = 5000f, Type = ItemDef.TypeItem, Unique = false, Useable = false, MaxStack = 0, IconName = "cargo_box" },
                new ItemDef { Name = "cash", Label = "Cash", Description = "Clean banknotes.", WeightGrams = 0f, Type = ItemDef.TypeItem, Unique = false, Useable = false, MaxStack = 0, IconName = "cash" },
                new ItemDef { Name = "dirty_money", Label = "Dirty Money", Description = "Unmarked bills of questionable origin.", WeightGrams = 0f, Type = ItemDef.TypeItem, Unique = false, Useable = false, MaxStack = 0, IconName = "dirty_money" },
                new ItemDef { Name = "handcuffs", Label = "Handcuffs", Description = "Steel restraints for detaining suspects.", WeightGrams = 400f, Type = ItemDef.TypeItem, Unique = false, Useable = false, MaxStack = 0, IconName = "handcuffs" },
                new ItemDef { Name = "rope", Label = "Tali", Description = "Strong coiled rope for tying up targets.", WeightGrams = 250f, Type = ItemDef.TypeItem, Unique = false, Useable = false, MaxStack = 0, IconName = "rope" },
                new ItemDef { Name = "id_card", Label = "ID Card", Description = "Official state identification card.", WeightGrams = 10f, Type = ItemDef.TypeItem, Unique = false, Useable = false, MaxStack = 0, IconName = "id_card" },
                new ItemDef { Name = "jerrycan", Label = "Jerrycan", Description = "Portable fuel container.", WeightGrams = 4500f, Type = ItemDef.TypeItem, Unique = false, Useable = false, MaxStack = 0, IconName = "jerrycan" },
                new ItemDef { Name = "phone", Label = "Phone", Description = "Personal smartphone.", WeightGrams = 200f, Type = ItemDef.TypeItem, Unique = false, Useable = false, MaxStack = 0, IconName = "phone" },
                new ItemDef { Name = "repair_kit", Label = "Repair Kit", Description = "Basic mechanical tools for field repairs.", WeightGrams = 2200f, Type = ItemDef.TypeItem, Unique = false, Useable = false, MaxStack = 0, IconName = "repair_kit" },

                // Fishing gear, catch & mystery loot (33)
                new ItemDef { Name = "fishing_rod", Label = "Fishing Rod", Description = "Sturdy fiberglass rod and reel for shore or sea fishing.", WeightGrams = 1200f, Type = ItemDef.TypeItem, Unique = false, Useable = true, MaxStack = 1, IconName = "fishing_rod" },
                new ItemDef { Name = "fishing_bait", Label = "Fishing Bait", Description = "Fresh worm bait used to lure common fish. Use to set as active bait.", WeightGrams = 25f, Type = ItemDef.TypeItem, Unique = false, Useable = true, MaxStack = 0, IconName = "fishing_bait" },
                new ItemDef { Name = "fishing_bait_dough", Label = "Sweet Dough Bait", Description = "Sweet freshwater bait that boosts Carp, Catfish, Pike & Sturgeon odds. Use to set as active bait.", WeightGrams = 30f, Type = ItemDef.TypeItem, Unique = false, Useable = true, MaxStack = 0, IconName = "fishing_bait_dough" },
                new ItemDef { Name = "fishing_bait_shrimp", Label = "Shrimp Bait", Description = "Premium shrimp bait. Attracts fish faster and boosts rare fish odds. Use to set as active bait.", WeightGrams = 35f, Type = ItemDef.TypeItem, Unique = false, Useable = true, MaxStack = 0, IconName = "fishing_bait_shrimp" },
                new ItemDef { Name = "fishing_bait_glow", Label = "Glow Jig Lure", Description = "Bioluminescent night & deep-sea lure. Strongly boosts legal rare catches like Marlin, Swordfish & Lobster.", WeightGrams = 45f, Type = ItemDef.TypeItem, Unique = false, Useable = true, MaxStack = 0, IconName = "fishing_bait_glow" },
                new ItemDef { Name = "fishing_bait_chum", Label = "Chum Lure", Description = "Pungent predator chum. Strongly attracts protected Stingrays, Sea Turtles & Sharks. Use to set as active bait.", WeightGrams = 80f, Type = ItemDef.TypeItem, Unique = false, Useable = true, MaxStack = 0, IconName = "fishing_bait_chum" },
                new ItemDef { Name = "fish_mackerel", Label = "Mackerel", Description = "Common coastal fish. Sell at a Fish Market.", WeightGrams = 600f, Type = ItemDef.TypeItem, Unique = false, Useable = false, MaxStack = 0, IconName = "fish_mackerel" },
                new ItemDef { Name = "fish_trout", Label = "Rainbow Trout", Description = "Classic freshwater river trout. Sell at a Fish Market.", WeightGrams = 800f, Type = ItemDef.TypeItem, Unique = false, Useable = false, MaxStack = 0, IconName = "fish_trout" },
                new ItemDef { Name = "fish_bass", Label = "Largemouth Bass", Description = "Popular freshwater game fish. Sell at a Fish Market.", WeightGrams = 1000f, Type = ItemDef.TypeItem, Unique = false, Useable = false, MaxStack = 0, IconName = "fish_bass" },
                new ItemDef { Name = "fish_catfish", Label = "Channel Catfish", Description = "Whiskered freshwater bottom-dweller. Sell at a Fish Market.", WeightGrams = 1400f, Type = ItemDef.TypeItem, Unique = false, Useable = false, MaxStack = 0, IconName = "fish_catfish" },
                new ItemDef { Name = "fish_pike", Label = "Northern Pike", Description = "Aggressive freshwater ambush predator. Sell at a Fish Market.", WeightGrams = 1500f, Type = ItemDef.TypeItem, Unique = false, Useable = false, MaxStack = 0, IconName = "fish_pike" },
                new ItemDef { Name = "fish_carp", Label = "Golden Carp", Description = "Prized heavy freshwater carp. Sell at a Fish Market.", WeightGrams = 1800f, Type = ItemDef.TypeItem, Unique = false, Useable = false, MaxStack = 0, IconName = "fish_carp" },
                new ItemDef { Name = "fish_sturgeon", Label = "Lake Sturgeon", Description = "Ancient giant freshwater fish. High value at a Fish Market.", WeightGrams = 2800f, Type = ItemDef.TypeItem, Unique = false, Useable = false, MaxStack = 0, IconName = "fish_sturgeon" },
                new ItemDef { Name = "fish_snapper", Label = "Red Snapper", Description = "Vibrant coastal reef fish. Sell at a Fish Market.", WeightGrams = 1200f, Type = ItemDef.TypeItem, Unique = false, Useable = false, MaxStack = 0, IconName = "fish_snapper" },
                new ItemDef { Name = "fish_salmon", Label = "Pacific Salmon", Description = "Prized pink-fleshed salmon. Sell at a Fish Market.", WeightGrams = 1450f, Type = ItemDef.TypeItem, Unique = false, Useable = false, MaxStack = 0, IconName = "fish_salmon" },
                new ItemDef { Name = "fish_crab", Label = "King Crab", Description = "Heavy spiny coastal crab. Sell at a Fish Market.", WeightGrams = 1400f, Type = ItemDef.TypeItem, Unique = false, Useable = false, MaxStack = 0, IconName = "fish_crab" },
                new ItemDef { Name = "fish_octopus", Label = "Pacific Octopus", Description = "Clever coastal cephalopod prized by chefs. Sell at a Fish Market.", WeightGrams = 2000f, Type = ItemDef.TypeItem, Unique = false, Useable = false, MaxStack = 0, IconName = "fish_octopus" },
                new ItemDef { Name = "fish_lobster", Label = "Spiny Lobster", Description = "Prized nocturnal coastal crustacean. Sell at a Fish Market.", WeightGrams = 1800f, Type = ItemDef.TypeItem, Unique = false, Useable = false, MaxStack = 0, IconName = "fish_lobster" },
                new ItemDef { Name = "fish_mahimahi", Label = "Mahi-Mahi", Description = "Fast, colorful offshore game fish. Sell at a Fish Market.", WeightGrams = 1800f, Type = ItemDef.TypeItem, Unique = false, Useable = false, MaxStack = 0, IconName = "fish_mahimahi" },
                new ItemDef { Name = "fish_tuna", Label = "Bluefin Tuna", Description = "Rare high-value ocean tuna. Sell at a Fish Market.", WeightGrams = 2500f, Type = ItemDef.TypeItem, Unique = false, Useable = false, MaxStack = 0, IconName = "fish_tuna" },
                new ItemDef { Name = "fish_swordfish", Label = "Swordfish", Description = "Massive deep-sea billfish. High value at a Fish Market.", WeightGrams = 3400f, Type = ItemDef.TypeItem, Unique = false, Useable = false, MaxStack = 0, IconName = "fish_swordfish" },
                new ItemDef { Name = "fish_marlin", Label = "Blue Marlin", Description = "Legendary offshore trophy billfish. Top legal payout at a Fish Market.", WeightGrams = 3800f, Type = ItemDef.TypeItem, Unique = false, Useable = false, MaxStack = 0, IconName = "fish_marlin" },
                new ItemDef { Name = "fish_stingray", Label = "Protected Stingray", Description = "Illegal protected marine species. Sell to a Black Market Fish Fence for dirty money.", WeightGrams = 2800f, Type = ItemDef.TypeItem, Unique = false, Useable = false, MaxStack = 0, IconName = "fish_stingray" },
                new ItemDef { Name = "fish_sea_turtle", Label = "Protected Sea Turtle", Description = "Illegal endangered sea turtle. High dirty money payout at a Black Market Fence.", WeightGrams = 3600f, Type = ItemDef.TypeItem, Unique = false, Useable = false, MaxStack = 0, IconName = "fish_sea_turtle" },
                new ItemDef { Name = "fish_tiger_shark", Label = "Juvenile Tiger Shark", Description = "Highly illegal endangered shark. High dirty money payout at a Black Market Fish Fence.", WeightGrams = 5400f, Type = ItemDef.TypeItem, Unique = false, Useable = false, MaxStack = 0, IconName = "fish_tiger_shark" },
                new ItemDef { Name = "fish_hammerhead", Label = "Hammerhead Shark", Description = "Apex endangered deep-sea shark. Massive dirty money payout at a Black Market Fence.", WeightGrams = 6800f, Type = ItemDef.TypeItem, Unique = false, Useable = false, MaxStack = 0, IconName = "fish_hammerhead" },
                new ItemDef { Name = "fish_loot_boot", Label = "Rusty Boot", Description = "Soggy leather boot pulled from the riverbed. Worth a few bucks as scrap.", WeightGrams = 1000f, Type = ItemDef.TypeItem, Unique = false, Useable = false, MaxStack = 0, IconName = "fish_loot_boot" },
                new ItemDef { Name = "fish_loot_bottle", Label = "Message in a Bottle", Description = "Corked glass bottle with a damp note and loose bills inside. Use to open or sell.", WeightGrams = 400f, Type = ItemDef.TypeItem, Unique = false, Useable = true, MaxStack = 0, IconName = "fish_loot_bottle" },
                new ItemDef { Name = "fish_loot_watch", Label = "Waterlogged Watch", Description = "Tarnished luxury watch recovered from the sea. Sell to a Black Market Fence.", WeightGrams = 180f, Type = ItemDef.TypeItem, Unique = false, Useable = false, MaxStack = 0, IconName = "fish_loot_watch" },
                new ItemDef { Name = "fish_loot_pearl", Label = "Black Pearl", Description = "Rare lustrous ocean pearl. Lightweight and valuable at a Fish Market.", WeightGrams = 50f, Type = ItemDef.TypeItem, Unique = false, Useable = false, MaxStack = 0, IconName = "fish_loot_pearl" },
                new ItemDef { Name = "fish_loot_chest", Label = "Sunken Chest", Description = "Barnacle-crusted lockbox from the depths. Use to pry open for cash & bait, or sell at a Fence.", WeightGrams = 3800f, Type = ItemDef.TypeItem, Unique = false, Useable = true, MaxStack = 0, IconName = "fish_loot_chest" },
                new ItemDef { Name = "fish_loot_coin", Label = "Sunken Gold Coin", Description = "Corroded gold shipwreck relic. High value at a Black Market Fence.", WeightGrams = 150f, Type = ItemDef.TypeItem, Unique = false, Useable = false, MaxStack = 0, IconName = "fish_loot_coin" },
                new ItemDef { Name = "fish_loot_case", Label = "Smuggler's Waterproof Case", Description = "Sealed contraband case fished from deep waters. Use to pry open for Dirty Money & gear, or sell at a Fence.", WeightGrams = 4200f, Type = ItemDef.TypeItem, Unique = false, Useable = true, MaxStack = 0, IconName = "fish_loot_case" }
            };
        }
    }
}
