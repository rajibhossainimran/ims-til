using FluentValidation;
using IMS.Application.Common.Exceptions;
using IMS.Application.Common.Interfaces;
using IMS.Application.Contracts.Identity;
using IMS.Domain.Entities.Identity;
using IMS.Domain.Entities.Organization;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace IMS.Application.Features.Identity.Users.Commands
{
    // ============= CREATE =============
    public class CreateUserCommand : UserInput, IRequest<long>
    {
        public string Username { get; set; } = string.Empty;
        public string Password { get; set; } = string.Empty;
    }

    public class CreateUserCommandValidator : UserInputValidator<CreateUserCommand>
    {
        public CreateUserCommandValidator()
        {
            // No '@', so a username can never equal someone's email.
            RuleFor(x => x.Username).Matches("^[A-Za-z0-9._-]{3,100}$")
                .WithMessage("Username must be 3-100 letters, digits, dots, dashes or underscores.");
            RuleFor(x => x.Password).MinimumLength(8).MaximumLength(72);
        }
    }

    public class CreateUserCommandHandler : IRequestHandler<CreateUserCommand, long>
    {
        private readonly IApplicationDbContext _context;
        private readonly IAccessGuard _guard;

        public CreateUserCommandHandler(IApplicationDbContext context, IAccessGuard guard)
        {
            _context = context;
            _guard = guard;
        }

        public async Task<long> Handle(CreateUserCommand request, CancellationToken cancellationToken)
        {
            var username = request.Username.ToLowerInvariant();
            if (await _context.Users.AnyAsync(u => u.Username == username, cancellationToken))
                throw new BadRequestException("Username is already in use.");

            var user = new User { Username = username, PasswordHash = BCrypt.Net.BCrypt.HashPassword(request.Password) };
            await UserInputApplier.ValidateAsync(request, null, _context, cancellationToken);
            await _guard.EnsureCanGrantRolesAsync(request.RoleIds);
            UserInputApplier.Apply(request, user);

            _context.Users.Add(user);
            await _context.SaveChangesAsync(cancellationToken);
            return user.Id;
        }
    }

    // ============= UPDATE =============
    public class UpdateUserCommand : UserInput, IRequest<bool>
    {
        public long Id { get; set; }
        public bool IsActive { get; set; } = true;
    }

    public class UpdateUserCommandValidator : UserInputValidator<UpdateUserCommand>
    {
    }

    public class UpdateUserCommandHandler : IRequestHandler<UpdateUserCommand, bool>
    {
        private readonly IApplicationDbContext _context;
        private readonly IAccessGuard _guard;
        private readonly IPermissionService _permissions;
        private readonly ICurrentUserService _currentUser;

        public UpdateUserCommandHandler(IApplicationDbContext context, IAccessGuard guard,
            IPermissionService permissions, ICurrentUserService currentUser)
        {
            _context = context;
            _guard = guard;
            _permissions = permissions;
            _currentUser = currentUser;
        }

        public async Task<bool> Handle(UpdateUserCommand request, CancellationToken cancellationToken)
        {
            var user = await _context.Users
                .Include(u => u.UserRoles)
                .Include(u => u.UserStores)
                .FirstOrDefaultAsync(u => u.Id == request.Id, cancellationToken)
                ?? throw new NotFoundException(nameof(User), request.Id);

            await UserInputApplier.ValidateAsync(request, user.Id, _context, cancellationToken);
            await _guard.EnsureCanManageUserAsync(user.Id);
            await _guard.EnsureCanGrantRolesAsync(request.RoleIds);

            // Also guarantees that the last super admin cannot be removed.
            if (user.Id == _currentUser.UserId &&
                (!request.IsActive || !user.UserRoles.Select(r => r.RoleId).ToHashSet().SetEquals(request.RoleIds)))
                throw new BadRequestException("You cannot deactivate yourself or change your own roles.");

            UserInputApplier.Apply(request, user);
            user.IsActive = request.IsActive;
            if (!user.IsActive) user.RevokeRefreshToken();

            await _context.SaveChangesAsync(cancellationToken);
            _permissions.InvalidateCacheForUser(user.Id);
            return true;
        }
    }

    // ============= RESET PASSWORD =============
    public class ResetUserPasswordCommand : IRequest<bool>
    {
        public long Id { get; set; }
        public string NewPassword { get; set; } = string.Empty;
    }

    public class ResetUserPasswordCommandValidator : AbstractValidator<ResetUserPasswordCommand>
    {
        public ResetUserPasswordCommandValidator() => RuleFor(x => x.NewPassword).MinimumLength(8).MaximumLength(72);
    }

    public class ResetUserPasswordCommandHandler : IRequestHandler<ResetUserPasswordCommand, bool>
    {
        private readonly IApplicationDbContext _context;
        private readonly IAccessGuard _guard;

        public ResetUserPasswordCommandHandler(IApplicationDbContext context, IAccessGuard guard)
        {
            _context = context;
            _guard = guard;
        }

        public async Task<bool> Handle(ResetUserPasswordCommand request, CancellationToken cancellationToken)
        {
            var user = await _context.Users.FirstOrDefaultAsync(u => u.Id == request.Id, cancellationToken)
                ?? throw new NotFoundException(nameof(User), request.Id);
            await _guard.EnsureCanManageUserAsync(user.Id);

            user.PasswordHash = BCrypt.Net.BCrypt.HashPassword(request.NewPassword);
            user.FailedLoginAttempts = 0;
            user.LockoutEnd = null;
            user.RevokeRefreshToken();
            await _context.SaveChangesAsync(cancellationToken);
            return true;
        }
    }

    internal static class UserInputApplier
    {
        private static string? Normalize(string? email) =>
            string.IsNullOrWhiteSpace(email) ? null : email.Trim().ToLowerInvariant();

        public static async Task ValidateAsync(
            UserInput input, long? userId, IApplicationDbContext context, CancellationToken cancellationToken)
        {
            var email = Normalize(input.Email);
            if (email != null && await context.Users.AnyAsync(u => u.Email == email && u.Id != userId, cancellationToken))
                throw new BadRequestException("Email is already in use.");

            if (input.DepartmentId != null &&
                !await context.Departments.AnyAsync(d => d.Id == input.DepartmentId, cancellationToken))
                throw new BadRequestException("Department does not exist.");

            input.RoleIds = input.RoleIds.Distinct().ToList();
            if (await context.Roles.CountAsync(r => input.RoleIds.Contains(r.Id), cancellationToken) != input.RoleIds.Count)
                throw new BadRequestException("One or more roles do not exist.");

            input.StoreIds = input.StoreIds.Distinct().ToList();
            if (await context.Stores.CountAsync(s => input.StoreIds.Contains(s.Id), cancellationToken) != input.StoreIds.Count)
                throw new BadRequestException("One or more stores do not exist.");
        }

        public static void Apply(UserInput input, User user)
        {
            user.FullName = input.FullName?.Trim();
            user.Email = Normalize(input.Email);
            user.Mobile = string.IsNullOrWhiteSpace(input.Mobile) ? null : input.Mobile.Trim();
            user.DepartmentId = input.DepartmentId;

            foreach (var role in user.UserRoles.Where(r => !input.RoleIds.Contains(r.RoleId)).ToList())
                user.UserRoles.Remove(role);
            foreach (var id in input.RoleIds.Except(user.UserRoles.Select(r => r.RoleId)).ToList())
                user.UserRoles.Add(new UserRole { RoleId = id });

            foreach (var store in user.UserStores.Where(s => !input.StoreIds.Contains(s.StoreId)).ToList())
                user.UserStores.Remove(store);
            foreach (var id in input.StoreIds.Except(user.UserStores.Select(s => s.StoreId)).ToList())
                user.UserStores.Add(new UserStore { StoreId = id });
        }
    }
}
