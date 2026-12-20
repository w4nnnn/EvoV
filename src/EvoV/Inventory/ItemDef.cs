using System.Runtime.Serialization;

namespace EvoV.Inventory
{
    /// <summary>
    /// Static catalog definition for one inventory item type. Ported from the qb-inventory
    /// item table (name/label/description/weight/type/unique/useable) with the server-only
    /// fields (image, server callbacks) dropped for single-player use.
    /// </summary>
    [DataContract]
    public class ItemDef
    {
        public const string TypeItem = "item";
        public const string TypeWeapon = "weapon";
        public const string TypeAmmo = "ammo";
        public const string TypeConsumable = "consumable";

        public const string NameCash = "cash";
        public const string NameDirtyMoney = "dirty_money";

        public static bool IsCashName(string defName) =>
            System.String.Equals(defName, NameCash, System.StringComparison.OrdinalIgnoreCase);

        public static bool IsMoneyName(string defName) =>
            IsCashName(defName) ||
            System.String.Equals(defName, NameDirtyMoney, System.StringComparison.OrdinalIgnoreCase);

        [DataMember]
        public string Name { get; set; } = string.Empty;

        [DataMember]
        public string Label { get; set; } = string.Empty;

        [DataMember]
        public string Description { get; set; } = string.Empty;

        /// <summary>Weight of one unit in grams (qb-inventory weight model).</summary>
        [DataMember]
        public float WeightGrams { get; set; }

        /// <summary>One of "item", "weapon", "ammo", "consumable".</summary>
        [DataMember]
        public string Type { get; set; } = TypeItem;

        /// <summary>Unique items (weapons) never stack and always occupy their own slot.</summary>
        [DataMember]
        public bool Unique { get; set; }

        /// <summary>Whether the item can be used via USE action or hotbar.</summary>
        [DataMember]
        public bool Useable { get; set; }

        /// <summary>Maximum units per stack; 0 means unlimited.</summary>
        [DataMember]
        public int MaxStack { get; set; }

        /// <summary>Weapon hash for type "weapon" items (GTA WeaponHash value).</summary>
        [DataMember]
        public uint WeaponHash { get; set; }

        /// <summary>Optional inventory ammo item name (e.g. "ammo_pistol") used for live reserve sync.</summary>
        [DataMember]
        public string AmmoItemName { get; set; } = string.Empty;

        /// <summary>Optional icon name; the core UI renders a type-colored initial fallback.</summary>
        [DataMember]
        public string IconName { get; set; } = string.Empty;

        /// <summary>Health restored on use (consumables); 0 means no effect.</summary>
        [DataMember]
        public int HealAmount { get; set; }

        /// <summary>Armor restored on use (consumables); 0 means no effect.</summary>
        [DataMember]
        public int ArmorAmount { get; set; }

        /// <summary>Hunger restored on use (consumables); 0 means no effect.</summary>
        [DataMember]
        public int HungerAmount { get; set; }

        /// <summary>Thirst restored on use (consumables); negative values dehydrate slightly.</summary>
        [DataMember]
        public int ThirstAmount { get; set; }

        /// <summary>Energy restored on use (consumables); 0 means no effect.</summary>
        [DataMember]
        public int EnergyAmount { get; set; }

        public bool IsWeaponType => string.Equals(Type, TypeWeapon, System.StringComparison.OrdinalIgnoreCase);

        public bool IsConsumableType => string.Equals(Type, TypeConsumable, System.StringComparison.OrdinalIgnoreCase);

        public bool IsCashItem => IsCashName(Name);

        public bool IsMoneyItem => IsMoneyName(Name);
    }
}
