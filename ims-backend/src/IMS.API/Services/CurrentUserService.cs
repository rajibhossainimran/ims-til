using System.Security.Claims;
using IMS.Application.Common.Interfaces;
using IMS.Domain.Entities.Identity;

namespace IMS.API.Services
{
    public class CurrentUserService : ICurrentUserService
    {
        private readonly IHttpContextAccessor _accessor;

        public CurrentUserService(IHttpContextAccessor accessor)
        {
            _accessor = accessor;
        }

        private ClaimsPrincipal? User => _accessor.HttpContext?.User;

        public long? UserId => long.TryParse(User?.FindFirstValue(ClaimTypes.NameIdentifier), out var id) ? id : null;
        public string? Username => User?.FindFirstValue(ClaimTypes.Name);
        public string? IpAddress => _accessor.HttpContext?.Connection.RemoteIpAddress?.ToString();
        public bool IsSuperAdmin => User?.IsInRole(Role.WellKnown.SuperAdmin) ?? false;
    }
}
