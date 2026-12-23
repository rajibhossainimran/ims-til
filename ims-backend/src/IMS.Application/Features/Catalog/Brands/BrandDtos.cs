namespace IMS.Application.Features.Catalog.Brands
{
    public class BrandDto
    {
        public long Id { get; set; }
        public string Name { get; set; } = string.Empty;
        public bool IsActive { get; set; }
    }
}
