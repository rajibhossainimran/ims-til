using IMS.Domain.Entities.Identity;

namespace IMS.Application.Common.Interfaces
{
    public sealed record AccessToken(string Token, DateTime ExpiresAt);

    public sealed record RefreshToken(string Token, string Hash, DateTime ExpiresAt);

    public interface ITokenService
    {
        AccessToken CreateAccessToken(User user, IEnumerable<string> roles);
        RefreshToken CreateRefreshToken();
        string HashRefreshToken(string token);
    }
}
