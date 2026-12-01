using FluentValidation;

namespace IMS.Application.Features.Identity.Users
{
    public class UserDto
    {
        public long Id { get; set; }
        public string Username { get; set; } = string.Empty;
        public string? FullName { get; set; }
        public string? Email { get; set; }
        public string? Mobile { get; set; }
        public string? Photo { get; set; } // changes with every upload
        public bool IsActive { get; set; }
        public long? DepartmentId { get; set; }
        public string? DepartmentName { get; set; }
        public DateTime? LastLoginAt { get; set; }
        public DateTime? LastSeenAt { get; set; }
        public bool IsOnline { get; set; }
        public DateTime CreatedAt { get; set; }
        public List<LookupDto> Roles { get; set; } = new();
        public List<LookupDto> Stores { get; set; } = new();
    }

    public class LookupDto
    {
        public long Id { get; set; }
        public string Name { get; set; } = string.Empty;
    }

    /// <summary>Fields shared by create and update.</summary>
    public abstract class UserInput
    {
        public string? FullName { get; set; }
        public string? Email { get; set; }
        public string? Mobile { get; set; }
        public long? DepartmentId { get; set; }
        public List<long> RoleIds { get; set; } = new();
        public List<long> StoreIds { get; set; } = new();
    }

    public abstract class UserInputValidator<T> : AbstractValidator<T> where T : UserInput
    {
        protected UserInputValidator()
        {
            RuleFor(x => x.FullName).NotEmpty().MaximumLength(200);
            RuleFor(x => x.Email).EmailAddress().MaximumLength(200).When(x => !string.IsNullOrWhiteSpace(x.Email));
            RuleFor(x => x.Mobile).MaximumLength(30);
            RuleFor(x => x.RoleIds).NotNull();
            RuleFor(x => x.StoreIds).NotNull();
        }
    }
}
