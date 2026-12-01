using FluentValidation;
using IMS.Application.Common.Exceptions;
using IMS.Application.Common.Interfaces;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace IMS.Application.Features.Auth.Commands
{
    // ============= REFRESH =============
    public class RefreshTokenCommand : IRequest<AuthTokensDto>
    {
        public string RefreshToken { get; set; } = string.Empty;
    }

    public class RefreshTokenCommandValidator : AbstractValidator<RefreshTokenCommand>
    {
        public RefreshTokenCommandValidator() => RuleFor(x => x.RefreshToken).NotEmpty().MaximumLength(200);
    }

    public class RefreshTokenCommandHandler : IRequestHandler<RefreshTokenCommand, AuthTokensDto>
    {
        private readonly IApplicationDbContext _context;
        private readonly ITokenService _tokens;

        public RefreshTokenCommandHandler(IApplicationDbContext context, ITokenService tokens)
        {
            _context = context;
            _tokens = tokens;
        }

        public async Task<AuthTokensDto> Handle(RefreshTokenCommand request, CancellationToken cancellationToken)
        {
            var hash = _tokens.HashRefreshToken(request.RefreshToken);
            var user = await _context.Users
                .Include(u => u.UserRoles).ThenInclude(ur => ur.Role)
                .FirstOrDefaultAsync(u => u.RefreshTokenHash == hash, cancellationToken);

            if (user == null || !user.IsActive || user.RefreshTokenExpiry <= DateTime.UtcNow)
                throw new UnauthorizedAccessException("Invalid or expired refresh token.");

            return await AuthTokenIssuer.IssueAsync(user, _context, _tokens, cancellationToken);
        }
    }

    // ============= LOGOUT =============
    public class LogoutCommand : IRequest<bool>
    {
    }

    public class LogoutCommandHandler : IRequestHandler<LogoutCommand, bool>
    {
        private readonly IApplicationDbContext _context;
        private readonly ICurrentUserService _currentUser;

        public LogoutCommandHandler(IApplicationDbContext context, ICurrentUserService currentUser)
        {
            _context = context;
            _currentUser = currentUser;
        }

        public async Task<bool> Handle(LogoutCommand request, CancellationToken cancellationToken)
        {
            var user = await _context.Users.FirstOrDefaultAsync(u => u.Id == _currentUser.UserId, cancellationToken);
            if (user == null) return true;
            user.RevokeRefreshToken();
            user.IsSignedIn = false;
            await _context.SaveChangesAsync(cancellationToken);
            return true;
        }
    }

    // ============= HEARTBEAT =============
    /// <summary>Tells that the user still has the system open.</summary>
    public class HeartbeatCommand : IRequest<bool>
    {
    }

    public class HeartbeatCommandHandler(IApplicationDbContext context, ICurrentUserService currentUser) : IRequestHandler<HeartbeatCommand, bool>
    {
        public async Task<bool> Handle(HeartbeatCommand request, CancellationToken cancellationToken)
        {
            // One statement, so it never conflicts with an edit of the same user and is not an audited change.
            var now = DateTime.UtcNow;
            var updated = await context.Users
                .Where(u => u.Id == currentUser.UserId && u.IsActive)
                .ExecuteUpdateAsync(s => s.SetProperty(u => u.LastSeenAt, now).SetProperty(u => u.IsSignedIn, true), cancellationToken);
            return updated > 0 ? true : throw new UnauthorizedAccessException();
        }
    }

    // ============= CHANGE PASSWORD =============
    public class ChangePasswordCommand : IRequest<bool>
    {
        public string CurrentPassword { get; set; } = string.Empty;
        public string NewPassword { get; set; } = string.Empty;
    }

    public class ChangePasswordCommandValidator : AbstractValidator<ChangePasswordCommand>
    {
        public ChangePasswordCommandValidator()
        {
            RuleFor(x => x.CurrentPassword).NotEmpty().MaximumLength(72);
            RuleFor(x => x.NewPassword).MinimumLength(8).MaximumLength(72);
        }
    }

    public class ChangePasswordCommandHandler : IRequestHandler<ChangePasswordCommand, bool>
    {
        private readonly IApplicationDbContext _context;
        private readonly ICurrentUserService _currentUser;

        public ChangePasswordCommandHandler(IApplicationDbContext context, ICurrentUserService currentUser)
        {
            _context = context;
            _currentUser = currentUser;
        }

        public async Task<bool> Handle(ChangePasswordCommand request, CancellationToken cancellationToken)
        {
            var user = await _context.Users
                .FirstOrDefaultAsync(u => u.Id == _currentUser.UserId && u.IsActive, cancellationToken)
                ?? throw new UnauthorizedAccessException();

            if (!BCrypt.Net.BCrypt.Verify(request.CurrentPassword, user.PasswordHash))
                throw new BadRequestException("Current password is incorrect.");

            user.PasswordHash = BCrypt.Net.BCrypt.HashPassword(request.NewPassword);
            user.RevokeRefreshToken();
            await _context.SaveChangesAsync(cancellationToken);
            return true;
        }
    }
}
