using FluentValidation;
using IMS.Application.Common.Exceptions;
using IMS.Application.Common.Interfaces;
using IMS.Application.Contracts.Identity;
using IMS.Domain.Entities.Identity;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace IMS.Application.Features.Identity.Roles.Commands
{
    // ============= SAVE (create when Id is 0, otherwise update) =============
    public class SaveRoleCommand : IRequest<long>
    {
        public long Id { get; set; }
        public string Name { get; set; } = string.Empty;
        public string? Description { get; set; }
        public int? PurchaseEditLimit { get; set; }
        public List<long> PermissionIds { get; set; } = new();
    }

    public class SaveRoleCommandValidator : AbstractValidator<SaveRoleCommand>
    {
        public SaveRoleCommandValidator()
        {
            RuleFor(x => x.Name).NotEmpty().MaximumLength(100);
            RuleFor(x => x.Description).MaximumLength(500);
            RuleFor(x => x.PurchaseEditLimit).InclusiveBetween(0, 100).When(x => x.PurchaseEditLimit.HasValue);
            RuleFor(x => x.PermissionIds).NotNull();
        }
    }

    public class SaveRoleCommandHandler : IRequestHandler<SaveRoleCommand, long>
    {
        private readonly IApplicationDbContext _context;
        private readonly IAccessGuard _guard;
        private readonly IPermissionService _permissions;

        public SaveRoleCommandHandler(IApplicationDbContext context, IAccessGuard guard, IPermissionService permissions)
        {
            _context = context;
            _guard = guard;
            _permissions = permissions;
        }

        public async Task<long> Handle(SaveRoleCommand request, CancellationToken cancellationToken)
        {
            Role role;
            if (request.Id == 0)
            {
                role = new Role();
                _context.Roles.Add(role);
            }
            else
            {
                role = await _context.Roles.Include(r => r.RolePermissions)
                    .FirstOrDefaultAsync(r => r.Id == request.Id, cancellationToken)
                    ?? throw new NotFoundException(nameof(Role), request.Id);
                if (role.IsSystemRole)
                    throw new BadRequestException("System roles cannot be changed.");
            }

            var name = request.Name.Trim();
            if (await _context.Roles.AnyAsync(r => r.Name.ToUpper() == name.ToUpper() && r.Id != request.Id, cancellationToken))
                throw new BadRequestException("Role name is already in use.");

            var ids = request.PermissionIds.Distinct().ToList();
            if (await _context.Permissions.CountAsync(p => ids.Contains(p.Id), cancellationToken) != ids.Count)
                throw new BadRequestException("One or more permissions do not exist.");

            // Covers both what is being granted and what is being taken away.
            await _guard.EnsureCanGrantPermissionsAsync(ids.Concat(role.RolePermissions.Select(p => p.PermissionId)));

            role.Name = name;
            role.Description = request.Description?.Trim();
            role.PurchaseEditLimit = request.PurchaseEditLimit;
            foreach (var removed in role.RolePermissions.Where(p => !ids.Contains(p.PermissionId)).ToList())
                role.RolePermissions.Remove(removed);
            foreach (var id in ids.Except(role.RolePermissions.Select(p => p.PermissionId)).ToList())
                role.RolePermissions.Add(new RolePermission { PermissionId = id });

            await _context.SaveChangesAsync(cancellationToken);
            await _permissions.InvalidateCacheForRoleAsync(role.Id);
            return role.Id;
        }
    }

    // ============= DELETE =============
    public class DeleteRoleCommand : IRequest<bool>
    {
        public long Id { get; set; }
    }

    public class DeleteRoleCommandHandler : IRequestHandler<DeleteRoleCommand, bool>
    {
        private readonly IApplicationDbContext _context;
        private readonly IAccessGuard _guard;

        public DeleteRoleCommandHandler(IApplicationDbContext context, IAccessGuard guard)
        {
            _context = context;
            _guard = guard;
        }

        public async Task<bool> Handle(DeleteRoleCommand request, CancellationToken cancellationToken)
        {
            var role = await _context.Roles.FirstOrDefaultAsync(r => r.Id == request.Id, cancellationToken)
                ?? throw new NotFoundException(nameof(Role), request.Id);
            if (role.IsSystemRole)
                throw new BadRequestException("System roles cannot be deleted.");
            if (await _context.UserRoles.AnyAsync(ur => ur.RoleId == role.Id, cancellationToken))
                throw new BadRequestException("Role is assigned to users.");
            if (await _context.ApprovalSteps.AnyAsync(s => s.RoleId == role.Id, cancellationToken) ||
                await _context.DocumentApprovalSteps.AnyAsync(s => s.RoleId == role.Id, cancellationToken))
                throw new BadRequestException("Role is used in approvals.");
            await _guard.EnsureCanGrantRolesAsync([role.Id]);

            _context.Roles.Remove(role);
            await _context.SaveChangesAsync(cancellationToken);
            return true;
        }
    }
}
