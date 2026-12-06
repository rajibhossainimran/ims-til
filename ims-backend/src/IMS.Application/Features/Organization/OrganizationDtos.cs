using FluentValidation;
using IMS.Domain.Enums;

namespace IMS.Application.Features.Organization
{
    public class DepartmentDto
    {
        public long Id { get; set; }
        public string Code { get; set; } = string.Empty;
        public string Name { get; set; } = string.Empty;
        public bool IsActive { get; set; }
    }

    public class StoreDto : DepartmentDto
    {
        public StoreType Type { get; set; }
        public long? DepartmentId { get; set; }
        public string? DepartmentName { get; set; }

        /// <summary>Set for a zone: the sub-store it belongs to.</summary>
        public long? ParentStoreId { get; set; }
        public string? ParentStoreName { get; set; }

        /// <summary>Number of zones; a sub-store with zones is a group that holds no stock of its own.</summary>
        public int ZoneCount { get; set; }
    }

    /// <summary>Create when Id is 0, otherwise update. Code is fixed after creation because documents print it.</summary>
    public abstract class SaveOrganizationUnitCommand
    {
        public long Id { get; set; }
        public string Code { get; set; } = string.Empty;
        public string Name { get; set; } = string.Empty;
        public bool IsActive { get; set; } = true;

        public string NormalizedCode => Code.Trim().ToUpperInvariant();
    }

    public abstract class SaveOrganizationUnitValidator<T> : AbstractValidator<T> where T : SaveOrganizationUnitCommand
    {
        protected SaveOrganizationUnitValidator()
        {
            RuleFor(x => x.Code).NotEmpty().MaximumLength(30).When(x => x.Id == 0);
            RuleFor(x => x.Name).NotEmpty().MaximumLength(200);
        }
    }
}
