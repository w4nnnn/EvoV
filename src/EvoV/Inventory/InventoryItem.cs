using System.Runtime.Serialization;

namespace EvoV.Inventory
{
    /// <summary>
    /// One concrete stack of items inside an inventory. Ported from the qb-inventory
    /// slot-indexed item record: DefName points into the catalog, Amount is the stack
    /// size, Serial identifies a unique weapon instance, and Ammo carries the loaded
    /// round count for weapon-as-item entries.
    /// </summary>
    [DataContract]
    public class InventoryItem
    {
        [DataMember]
        public string DefName { get; set; } = string.Empty;

        [DataMember]
        public int Slot { get; set; }

        [DataMember]
        public int Amount { get; set; }

        /// <summary>Instance serial for unique (non-stackable) weapons; empty otherwise.</summary>
        [DataMember]
        public string Serial { get; set; } = string.Empty;

        /// <summary>Loaded ammo for weapon items; 0 otherwise.</summary>
        [DataMember]
        public int Ammo { get; set; }
    }
}
