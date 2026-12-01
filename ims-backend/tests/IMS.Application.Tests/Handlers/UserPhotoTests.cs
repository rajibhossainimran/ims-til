using IMS.Application.Common.Exceptions;
using IMS.Application.Common.Interfaces;
using IMS.Application.Contracts.Identity;
using IMS.Application.Features.Identity.Users;
using IMS.Domain.Entities.Identity;
using IMS.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Moq;

namespace IMS.Application.Tests.Handlers
{
    public class UserPhotoTests : IDisposable
    {
        private static readonly byte[] Jpeg = [0xFF, 0xD8, 0xFF, 0xE0, 1, 2, 3];

        private readonly ApplicationDbContext _context = new(new DbContextOptionsBuilder<ApplicationDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString()).Options);
        private readonly Mock<ICurrentUserService> _currentUser = new();
        private readonly Mock<IPermissionService> _permissions = new();
        private readonly Mock<IAccessGuard> _guard = new();
        private readonly MemoryStorage _storage = new();
        private readonly User _self = new() { Username = "self" };
        private readonly User _other = new() { Username = "other" };

        public UserPhotoTests()
        {
            _context.Users.AddRange(_self, _other);
            _context.SaveChanges();
            _currentUser.Setup(x => x.UserId).Returns(_self.Id);
        }

        public void Dispose() => _context.Dispose();

        private void Grant(string action) =>
            _permissions.Setup(x => x.HasPermissionAsync(_self.Id, "USER_MANAGEMENT", action)).ReturnsAsync(true);

        private Task<string> Set(User user, byte[]? content = null) =>
            new SetUserPhotoCommandHandler(_context, _storage, _currentUser.Object, _permissions.Object, _guard.Object)
                .Handle(new SetUserPhotoCommand { UserId = user.Id, Content = content ?? Jpeg }, default);

        private Task<bool> Remove(User user) =>
            new RemoveUserPhotoCommandHandler(_context, _storage, _currentUser.Object, _permissions.Object, _guard.Object)
                .Handle(new RemoveUserPhotoCommand { UserId = user.Id }, default);

        private Task<UserPhotoDto> View(User user) =>
            new GetUserPhotoQueryHandler(_context, _storage, _currentUser.Object, _permissions.Object)
                .Handle(new GetUserPhotoQuery { UserId = user.Id }, default);

        [Fact]
        public async Task OwnPhoto_IsReplacedAndRemoved_WithoutLeavingFiles()
        {
            var first = await Set(_self);
            var second = await Set(_self);
            Assert.NotEqual(first, second);
            Assert.Equal([second], _storage.Files.Keys);

            var photo = await View(_self);
            Assert.Equal(("image/jpeg", Jpeg.Length), (photo.ContentType, photo.Content.Length));

            await Remove(_self);
            Assert.Empty(_storage.Files);
            Assert.Null(_self.PhotoName);
            await Assert.ThrowsAsync<NotFoundException>(() => View(_self));
        }

        [Fact]
        public async Task OtherUsersPhoto_NeedsPermission()
        {
            await Assert.ThrowsAsync<ForbiddenAccessException>(() => Set(_other));
            await Assert.ThrowsAsync<ForbiddenAccessException>(() => Remove(_other));
            await Assert.ThrowsAsync<ForbiddenAccessException>(() => View(_other));

            Grant("UPDATE");
            Grant("VIEW");
            await Set(_other);
            Assert.NotEmpty((await View(_other)).Content);
        }

        [Fact]
        public async Task OtherUsersPhoto_RespectsTheAccessGuard()
        {
            Grant("UPDATE");
            _guard.Setup(x => x.EnsureCanManageUserAsync(_other.Id)).ThrowsAsync(new ForbiddenAccessException());
            await Assert.ThrowsAsync<ForbiddenAccessException>(() => Set(_other));
            Assert.Empty(_storage.Files);
        }

        [Fact]
        public async Task InactiveUser_CannotChangeOwnPhoto()
        {
            _self.IsActive = false;
            await _context.SaveChangesAsync();
            await Assert.ThrowsAsync<UnauthorizedAccessException>(() => Set(_self));
        }

        [Theory]
        [InlineData("<svg onload=alert(1)>", false)]
        [InlineData("%PDF-1.7", false)]
        [InlineData("RIFF1234WEBPVP8 ", true)]
        [InlineData("RIFF1234WAVEfmt ", false)]
        [InlineData("", false)]
        public void OnlyRealImagesAreAccepted(string content, bool valid) =>
            Assert.Equal(valid, new SetUserPhotoCommandValidator()
                .Validate(new SetUserPhotoCommand { Content = System.Text.Encoding.ASCII.GetBytes(content) }).IsValid);

        [Fact]
        public void LargePhoto_IsRefused()
        {
            var content = new byte[SetUserPhotoCommand.MaxBytes + 1];
            Jpeg.CopyTo(content, 0);
            Assert.False(new SetUserPhotoCommandValidator().Validate(new SetUserPhotoCommand { Content = content }).IsValid);
        }

        private class MemoryStorage : IFileStorage
        {
            public Dictionary<string, byte[]> Files { get; } = [];

            public Task<string> SaveAsync(byte[] content, string extension, CancellationToken cancellationToken)
            {
                var name = $"{Guid.NewGuid():N}{extension}";
                Files[name] = content;
                return Task.FromResult(name);
            }

            public Task<byte[]?> ReadAsync(string storedName, CancellationToken cancellationToken) =>
                Task.FromResult(Files.GetValueOrDefault(storedName));

            public void Delete(string storedName) => Files.Remove(storedName);
        }
    }
}
