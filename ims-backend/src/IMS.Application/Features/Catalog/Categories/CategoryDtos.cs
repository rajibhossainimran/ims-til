namespace IMS.Application.Features.Catalog.Categories
{
    public class CategoryDto
    {
        public long Id { get; set; }
        public string Code { get; set; } = string.Empty;
        public string Name { get; set; } = string.Empty;
        public bool RequiresDistributionApproval { get; set; }
        public bool IsActive { get; set; }
        public int ItemCount { get; set; }
    }
}
