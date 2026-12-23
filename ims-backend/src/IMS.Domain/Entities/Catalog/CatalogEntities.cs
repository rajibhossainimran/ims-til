using IMS.Domain.Common;
using IMS.Domain.Enums;

namespace IMS.Domain.Entities.Catalog
{
    public abstract class CatalogEntity : Entity, IAuditableEntity
    {
        public string Name { get; set; } = string.Empty;
        public bool IsActive { get; set; } = true;

        public DateTime CreatedAt { get; set; }
        public long? CreatedBy { get; set; }
        public DateTime? UpdatedAt { get; set; }
        public long? UpdatedBy { get; set; }
    }

    public class Category : CatalogEntity
    {
        public string Code { get; set; } = string.Empty;

        /// <summary>Vouchers containing an item of this category need approval before dispatch.</summary>
        public bool RequiresDistributionApproval { get; set; }

        public ICollection<Item> Items { get; set; } = new List<Item>();
    }

    public class Brand : CatalogEntity
    {
    }

    public class Unit : CatalogEntity
    {
        public string Code { get; set; } = string.Empty;

        /// <summary>False for countable units such as Pcs; true for measured ones such as Mtr.</summary>
        public bool AllowsDecimal { get; set; }
    }

    public class Item : CatalogEntity
    {
        public string Sku { get; set; } = string.Empty;
        public string? Description { get; set; }

        public long CategoryId { get; set; }
        public Category Category { get; set; } = null!;

        /// <summary>Stock is always kept in this unit.</summary>
        public long BaseUnitId { get; set; }
        public Unit BaseUnit { get; set; } = null!;

        /// <summary>Low-stock threshold in base units; 0 means no alert.</summary>
        public decimal MinimumStock { get; set; }

        public TrackingMode TrackingMode { get; set; } = TrackingMode.None;
        public bool HasExpiry { get; set; }

        public ICollection<ItemUnit> AlternateUnits { get; set; } = new List<ItemUnit>();
    }

    /// <summary>1 alternate unit = Factor base units, for example 1 Box = 305 Mtr.</summary>
    public class ItemUnit
    {
        public long ItemId { get; set; }
        public Item Item { get; set; } = null!;

        public long UnitId { get; set; }
        public Unit Unit { get; set; } = null!;

        public decimal Factor { get; set; }
    }
}
