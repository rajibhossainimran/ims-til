using FluentValidation;
using IMS.Application.Common.Interfaces;
using MediatR;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;

namespace IMS.Application.Features.Auth.Commands
{
    public class LoginCommand : IRequest<AuthTokensDto>
    {
        /// <summary>Username or email.</summary>
        public string Identifier { get; set; } = string.Empty;
        public string Password { get; set; } = string.Empty;
    }

    public class LoginCommandValidator : AbstractValidator<LoginCommand>
    {
        public LoginCommandValidator()
        {
            RuleFor(x => x.Identifier).NotEmpty().MaximumLength(200);
            RuleFor(x => x.Password).NotEmpty().MaximumLength(72);
        }
    }

    public class LoginCommandHandler : IRequestHandler<LoginCommand, AuthTokensDto>
    {
        private const string InvalidMessage = "Invalid credentials.";
        private static readonly string DummyHash = BCrypt.Net.BCrypt.HashPassword(Guid.NewGuid().ToString());

        private readonly IApplicationDbContext _context;
        private readonly ITokenService _tokens;
        private readonly IConfiguration _configuration;

        public LoginCommandHandler(IApplicationDbContext context, ITokenService tokens, IConfiguration configuration)
        {
            _context = context;
            _tokens = tokens;
            _configuration = configuration;
        }

        public async Task<AuthTokensDto> Handle(LoginCommand request, CancellationToken cancellationToken)
        {
            var identifier = request.Identifier.Trim().ToLowerInvariant();
            // A username match wins, so nobody can shadow an account by using its username as their email.
            var user = await _context.Users
                .Include(u => u.UserRoles).ThenInclude(ur => ur.Role)
                .Where(u => u.Username == identifier || u.Email == identifier)
                .OrderByDescending(u => u.Username == identifier)
                .FirstOrDefaultAsync(cancellationToken);

            // Same work and same message whether or not the account exists.
            var passwordOk = BCrypt.Net.BCrypt.Verify(request.Password, user?.PasswordHash ?? DummyHash);
            if (user == null || !user.IsActive)
                throw new UnauthorizedAccessException(InvalidMessage);

            if (user.LockoutEnd > DateTime.UtcNow)
                throw new UnauthorizedAccessException("Account is temporarily locked. Please try again later.");

            if (!passwordOk)
            {
                user.FailedLoginAttempts++;
                if (user.FailedLoginAttempts >= GetSetting("MaxFailedLoginAttempts", 5))
                {
                    user.LockoutEnd = DateTime.UtcNow.AddMinutes(GetSetting("AccountLockoutMinutes", 15));
                    user.FailedLoginAttempts = 0;
                }
                await _context.SaveChangesAsync(cancellationToken);
                throw new UnauthorizedAccessException(InvalidMessage);
            }

            user.FailedLoginAttempts = 0;
            user.LockoutEnd = null;
            user.LastLoginAt = DateTime.UtcNow;
            return await AuthTokenIssuer.IssueAsync(user, _context, _tokens, cancellationToken);
        }

        private int GetSetting(string name, int fallback) =>
            int.TryParse(_configuration[$"SecuritySettings:{name}"], out var value) ? value : fallback;
    }
}
