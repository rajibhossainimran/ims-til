namespace IMS.Application.Features.Auth
{
    public class AuthTokensDto
    {
        public string AccessToken { get; set; } = string.Empty;
        public DateTime ExpiresAt { get; set; }
        public string RefreshToken { get; set; } = string.Empty;
    }

    public class CurrentUserDto
    {
        public long Id { get; set; }
        public string Username { get; set; } = string.Empty;
        public string? FullName { get; set; }
        public string? Email { get; set; }
        public string? Photo { get; set; } // changes with every upload
        public bool IsSuperAdmin { get; set; }
        public List<string> Roles { get; set; } = new();
        public List<string> Permissions { get; set; } = new();
        public List<long> StoreIds { get; set; } = new();
    }
}
