using System.Security.Cryptography;
using System.Text;
using IMS.Application.Common.Interfaces;
using IMS.Domain.Entities.Identity;
using Microsoft.Extensions.Configuration;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;

namespace IMS.Infrastructure.Security
{
    public class TokenService : ITokenService
    {
        private readonly IConfiguration _configuration;

        public TokenService(IConfiguration configuration)
        {
            _configuration = configuration;
        }

        /// <summary>JWT_SECRET wins over JwtSettings:Secret. Used by both token creation and validation.</summary>
        public static SymmetricSecurityKey GetSigningKey(IConfiguration configuration)
        {
            var secret = Environment.GetEnvironmentVariable("JWT_SECRET") ?? configuration["JwtSettings:Secret"];
            if (string.IsNullOrEmpty(secret) || Encoding.UTF8.GetByteCount(secret) < 32)
                throw new InvalidOperationException("Set JWT_SECRET (or user-secret JwtSettings:Secret) to at least 32 bytes.");
            return new SymmetricSecurityKey(Encoding.UTF8.GetBytes(secret));
        }

        public AccessToken CreateAccessToken(User user, IEnumerable<string> roles)
        {
            var expires = DateTime.UtcNow.AddMinutes(_configuration.GetValue("JwtSettings:ExpiryMinutes", 120));
            var token = new JsonWebTokenHandler().CreateToken(new SecurityTokenDescriptor
            {
                Issuer = _configuration["JwtSettings:Issuer"],
                Audience = _configuration["JwtSettings:Audience"],
                Expires = expires,
                SigningCredentials = new SigningCredentials(GetSigningKey(_configuration), SecurityAlgorithms.HmacSha256),
                Claims = new Dictionary<string, object>
                {
                    [JwtRegisteredClaimNames.Sub] = user.Id.ToString(),
                    [JwtRegisteredClaimNames.UniqueName] = user.Username,
                    [JwtRegisteredClaimNames.Jti] = Guid.NewGuid().ToString(),
                    ["role"] = roles.ToArray()
                }
            });
            return new AccessToken(token, expires);
        }

        public RefreshToken CreateRefreshToken()
        {
            var token = Convert.ToBase64String(RandomNumberGenerator.GetBytes(64));
            var expires = DateTime.UtcNow.AddDays(_configuration.GetValue("JwtSettings:RefreshTokenExpiryDays", 7));
            return new RefreshToken(token, HashRefreshToken(token), expires);
        }

        public string HashRefreshToken(string token) =>
            Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(token)));
    }
}
