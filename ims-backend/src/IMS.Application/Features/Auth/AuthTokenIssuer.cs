using IMS.Application.Common.Interfaces;
using IMS.Domain.Entities.Identity;

namespace IMS.Application.Features.Auth
{
    internal static class AuthTokenIssuer
    {
        /// <summary>Requires UserRoles.Role to be loaded. Replaces any earlier refresh token.</summary>
        public static async Task<AuthTokensDto> IssueAsync(
            User user, IApplicationDbContext context, ITokenService tokens, CancellationToken cancellationToken)
        {
            var access = tokens.CreateAccessToken(user, user.UserRoles.Select(ur => ur.Role.Name));
            var refresh = tokens.CreateRefreshToken();
            user.RefreshTokenHash = refresh.Hash;
            user.RefreshTokenExpiry = refresh.ExpiresAt;
            await context.SaveChangesAsync(cancellationToken);

            return new AuthTokensDto
            {
                AccessToken = access.Token,
                ExpiresAt = access.ExpiresAt,
                RefreshToken = refresh.Token
            };
        }
    }
}
