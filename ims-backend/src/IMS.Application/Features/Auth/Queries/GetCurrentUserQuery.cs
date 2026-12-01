using IMS.Application.Common.Interfaces;
using IMS.Application.Contracts.Identity;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace IMS.Application.Features.Auth.Queries
{
    public class GetCurrentUserQuery : IRequest<CurrentUserDto>
    {
    }

    public class GetCurrentUserQueryHandler : IRequestHandler<GetCurrentUserQuery, CurrentUserDto>
    {
        private readonly IApplicationDbContext _context;
        private readonly ICurrentUserService _currentUser;
        private readonly IPermissionService _permissions;

        public GetCurrentUserQueryHandler(
            IApplicationDbContext context, ICurrentUserService currentUser, IPermissionService permissions)
        {
            _context = context;
            _currentUser = currentUser;
            _permissions = permissions;
        }

        public async Task<CurrentUserDto> Handle(GetCurrentUserQuery request, CancellationToken cancellationToken)
        {
            var dto = await _context.Users
                .Where(u => u.Id == _currentUser.UserId && u.IsActive)
                .Select(u => new CurrentUserDto
                {
                    Id = u.Id,
                    Username = u.Username,
                    FullName = u.FullName,
                    Email = u.Email,
                    Photo = u.PhotoName,
                    Roles = u.UserRoles.Select(ur => ur.Role.Name).ToList(),
                    StoreIds = u.UserStores.Select(us => us.StoreId).ToList()
                })
                .FirstOrDefaultAsync(cancellationToken) ?? throw new UnauthorizedAccessException();

            var snapshot = await _permissions.GetPermissionsAsync(dto.Id);
            dto.IsSuperAdmin = snapshot.IsSuperAdmin;
            dto.Permissions = snapshot.Codes.Order().ToList();
            return dto;
        }
    }
}
