using IMS.Application.Common.Interfaces;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace IMS.Application.Features.Identity.Roles.Queries
{
    public class GetRolesQuery : IRequest<List<RoleDto>>
    {
    }

    public class GetRolesQueryHandler : IRequestHandler<GetRolesQuery, List<RoleDto>>
    {
        private readonly IApplicationDbContext _context;

        public GetRolesQueryHandler(IApplicationDbContext context)
        {
            _context = context;
        }

        public Task<List<RoleDto>> Handle(GetRolesQuery request, CancellationToken cancellationToken) =>
            _context.Roles.AsNoTracking()
                .OrderBy(r => r.Name)
                .Select(r => new RoleDto
                {
                    Id = r.Id,
                    Name = r.Name,
                    Description = r.Description,
                    IsSystemRole = r.IsSystemRole,
                    PurchaseEditLimit = r.PurchaseEditLimit,
                    UserCount = r.UserRoles.Count,
                    PermissionIds = r.RolePermissions.Select(p => p.PermissionId).ToList()
                })
                .ToListAsync(cancellationToken);
    }

    public class GetPermissionsQuery : IRequest<List<PermissionDto>>
    {
    }

    public class GetPermissionsQueryHandler : IRequestHandler<GetPermissionsQuery, List<PermissionDto>>
    {
        private readonly IApplicationDbContext _context;

        public GetPermissionsQueryHandler(IApplicationDbContext context)
        {
            _context = context;
        }

        public Task<List<PermissionDto>> Handle(GetPermissionsQuery request, CancellationToken cancellationToken) =>
            _context.Permissions.AsNoTracking()
                .OrderBy(p => p.Module).ThenBy(p => p.Action)
                .Select(p => new PermissionDto { Id = p.Id, Module = p.Module, Action = p.Action, Code = p.Code })
                .ToListAsync(cancellationToken);
    }
}
