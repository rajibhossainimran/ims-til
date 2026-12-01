using IMS.Application.Common.Exceptions;
using IMS.Application.Common.Interfaces;
using IMS.Application.Features.Auth.Commands;
using IMS.Application.Features.Identity.Roles.Commands;
using IMS.Application.Features.Identity.Users.Commands;
using IMS.Application.Features.Organization.Stores.Commands;
using IMS.Domain.Entities.Identity;
using IMS.Domain.Entities.Organization;
using IMS.Domain.Enums;
using IMS.Infrastructure.Identity;
using IMS.Infrastructure.Persistence;
using IMS.Infrastructure.Persistence.Interceptors;
using IMS.Infrastructure.Security;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;

namespace IMS.Application.Tests.Handlers
{
    public class FoundationTests : IDisposable
    {
        private readonly Mock<ICurrentUserService> _currentUser = new();
        private readonly MemoryCache _cache = new(new MemoryCacheOptions());
        private readonly ApplicationDbContext _context;
        private readonly PermissionService _permissions;
        private readonly AccessGuard _guard;
        private readonly TokenService _tokens;
        private readonly IConfiguration _configuration;

        public FoundationTests()
        {
            _configuration = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["JwtSettings:Secret"] = new string('x', 40),
                ["SeedAdmin:Username"] = "Admin",
                ["SeedAdmin:Password"] = "admin-password"
            }).Build();
            _context = new ApplicationDbContext(new DbContextOptionsBuilder<ApplicationDbContext>()
                .UseInMemoryDatabase(Guid.NewGuid().ToString())
                .AddInterceptors(new AuditableEntityInterceptor(_currentUser.Object))
                .Options);
            _permissions = new PermissionService(_context, _cache);
            _guard = new AccessGuard(_context, _permissions, _currentUser.Object);
            _tokens = new TokenService(_configuration);
            Seed().GetAwaiter().GetResult();
        }

        public void Dispose() => _context.Dispose();

        private Task Seed() => new ApplicationDbContextInitialiser(
            _context, _configuration, NullLogger<ApplicationDbContextInitialiser>.Instance).SeedAsync();

        private User Admin => _context.Users.Single(u => u.Username == "admin");
        private Role SuperAdmin => _context.Roles.Single(r => r.Name == Role.WellKnown.SuperAdmin);
        private long PermissionId(string code) => _context.Permissions.Single(p => p.Code == code).Id;
        private void ActAs(long id) => _currentUser.Setup(x => x.UserId).Returns(id);

        private LoginCommandHandler LoginHandler => new(_context, _tokens, _configuration);
        private SaveRoleCommandHandler RoleHandler => new(_context, _guard, _permissions);
        private CreateUserCommandHandler CreateHandler => new(_context, _guard);
        private UpdateUserCommandHandler UpdateHandler => new(_context, _guard, _permissions, _currentUser.Object);

        private Task<Features.Auth.AuthTokensDto> Login(string password) =>
            LoginHandler.Handle(new LoginCommand { Identifier = "ADMIN", Password = password }, default);

        /// <summary>Creates a user manager who holds only user and role management permissions.</summary>
        private async Task<long> CreateManager()
        {
            ActAs(Admin.Id);
            var roleId = await RoleHandler.Handle(new SaveRoleCommand
            {
                Name = "Manager",
                PermissionIds = [PermissionId("USER_MANAGEMENT.UPDATE"), PermissionId("ROLE_MANAGEMENT.CREATE")]
            }, default);
            return await CreateHandler.Handle(new CreateUserCommand
            {
                Username = "manager", Password = "manager-pass", FullName = "M", RoleIds = [roleId]
            }, default);
        }

        [Fact]
        public async Task Seed_IsIdempotent()
        {
            var before = _context.Permissions.Count();
            await Seed();
            Assert.Equal(before, _context.Permissions.Count());
            Assert.Single(_context.Users);
            Assert.Single(_context.Stores);
        }

        [Fact]
        public async Task Login_LocksAfterFiveFailures()
        {
            for (var i = 0; i < 5; i++)
                await Assert.ThrowsAsync<UnauthorizedAccessException>(() => Login("wrong"));
            await Assert.ThrowsAsync<UnauthorizedAccessException>(() => Login("admin-password"));
        }

        [Fact]
        public async Task RefreshToken_WorksOnlyOnce()
        {
            var first = await Login("admin-password");
            var handler = new RefreshTokenCommandHandler(_context, _tokens);
            var command = new RefreshTokenCommand { RefreshToken = first.RefreshToken };
            await handler.Handle(command, default);
            await Assert.ThrowsAsync<UnauthorizedAccessException>(() => handler.Handle(command, default));
            Assert.DoesNotContain(_context.Users, u => u.RefreshTokenHash == first.RefreshToken);
        }

        [Fact]
        public async Task Manager_CannotEscalate()
        {
            var managerId = await CreateManager();
            ActAs(managerId);

            await Assert.ThrowsAsync<ForbiddenAccessException>(() => RoleHandler.Handle(new SaveRoleCommand
            {
                Name = "Evil", PermissionIds = [PermissionId("PURCHASE.CREATE")]
            }, default));
            await Assert.ThrowsAsync<ForbiddenAccessException>(() => CreateHandler.Handle(new CreateUserCommand
            {
                Username = "evil", Password = "evil-pass1", FullName = "E", RoleIds = [SuperAdmin.Id]
            }, default));
            await Assert.ThrowsAsync<ForbiddenAccessException>(() =>
                new ResetUserPasswordCommandHandler(_context, _guard).Handle(
                    new ResetUserPasswordCommand { Id = Admin.Id, NewPassword = "taken-over" }, default));
        }

        [Fact]
        public async Task Deactivation_RemovesPermissionsImmediately()
        {
            var managerId = await CreateManager();
            Assert.True(await _permissions.HasPermissionAsync(managerId, "USER_MANAGEMENT", "UPDATE"));

            await UpdateHandler.Handle(new UpdateUserCommand { Id = managerId, FullName = "M", IsActive = false }, default);
            Assert.False(await _permissions.HasPermissionAsync(managerId, "USER_MANAGEMENT", "UPDATE"));
        }

        [Fact]
        public async Task User_CannotDeactivateSelf()
        {
            ActAs(Admin.Id);
            await Assert.ThrowsAsync<BadRequestException>(() => UpdateHandler.Handle(new UpdateUserCommand
            {
                Id = Admin.Id, FullName = "A", IsActive = false, RoleIds = [SuperAdmin.Id]
            }, default));
        }

        [Fact]
        public async Task SystemRole_CannotBeChanged()
        {
            ActAs(Admin.Id);
            await Assert.ThrowsAsync<BadRequestException>(() =>
                RoleHandler.Handle(new SaveRoleCommand { Id = SuperAdmin.Id, Name = "X" }, default));
        }

        [Fact]
        public async Task NewStore_IsAlwaysSub_AndMainStoreStaysActive()
        {
            var handler = new SaveStoreCommandHandler(_context);
            var id = await handler.Handle(new SaveStoreCommand { Code = " mirpur ", Name = "Mirpur" }, default);
            var store = _context.Stores.Single(s => s.Id == id);
            Assert.Equal((StoreType.Sub, "MIRPUR"), (store.Type, store.Code));

            await Assert.ThrowsAsync<BadRequestException>(() =>
                handler.Handle(new SaveStoreCommand { Code = "Mirpur", Name = "Again" }, default));
            var main = _context.Stores.Single(s => s.Type == StoreType.Main);
            await Assert.ThrowsAsync<BadRequestException>(() =>
                handler.Handle(new SaveStoreCommand { Id = main.Id, Name = "Main", IsActive = false }, default));
        }

        [Fact]
        public async Task Audit_RecordsActor_AndNeverPasswordHash()
        {
            var managerId = await CreateManager();
            var logs = await _context.AuditLogs.ToListAsync();
            Assert.Contains(logs, l => l.EntityType == nameof(User) && l.EntityKey == managerId.ToString() && l.ActorId == Admin.Id);
            var hash = _context.Users.Single(u => u.Id == managerId).PasswordHash;
            Assert.DoesNotContain(logs, l => l.ChangesJson.Contains(hash) || l.ChangesJson.Contains("$2a$"));
        }
    }
}
