namespace IMS.Application.Features.Catalog.Units
{
    public class UnitDto
    {
        public long Id { get; set; }
        public string Code { get; set; } = string.Empty;
        public string Name { get; set; } = string.Empty;
        public bool AllowsDecimal { get; set; }
        public bool IsActive { get; set; }
    }
}
