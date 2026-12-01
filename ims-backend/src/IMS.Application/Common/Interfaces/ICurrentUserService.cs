namespace IMS.Application.Common.Interfaces
{
    public interface ICurrentUserService
    {
        long? UserId { get; }
        string? Username { get; }
        string? IpAddress { get; }
        bool IsSuperAdmin { get; }
    }
}
