using IMS.Domain.Enums;

namespace IMS.Application.Features.Catalog.Items
{
    public class ItemDto
    {
        public long Id { get; set; }
        public string Sku { get; set; } = string.Empty;
        public string Name { get; set; } = string.Empty;
        public string? Description { get; set; }
        public long CategoryId { get; set; }
        public string CategoryName { get; set; } = string.Empty;
        public bool RequiresDistributionApproval { get; set; }
        public long BaseUnitId { get; set; }
        public string BaseUnitName { get; set; } = string.Empty;
        public decimal MinimumStock { get; set; }
        public TrackingMode TrackingMode { get; set; }
        public bool HasExpiry { get; set; }
        public bool IsActive { get; set; }
        public List<ItemUnitDto> AlternateUnits { get; set; } = new();
    }

    public class ItemUnitDto
    {
        public long UnitId { get; set; }
        public string UnitName { get; set; } = string.Empty;
        public decimal Factor { get; set; }
    }

    public class ItemUnitInput
    {
        public long UnitId { get; set; }

        /// <summary>How many base units one of this unit holds.</summary>
        public decimal Factor { get; set; }
    }
}
