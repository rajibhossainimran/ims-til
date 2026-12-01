using FluentValidation;
using IMS.Application.Common.Exceptions;
using IMS.Application.Common.Interfaces;
using IMS.Application.Contracts.Identity;
using IMS.Domain.Constants;
using IMS.Domain.Entities.Identity;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace IMS.Application.Features.Identity.Users
{
    /// <summary>The content decides the type, not the extension or the content type sent by the client.</summary>
    internal static class PhotoFormat
    {
        public static string? ExtensionOf(ReadOnlySpan<byte> content) =>
            content.StartsWith((ReadOnlySpan<byte>)[0xFF, 0xD8, 0xFF]) ? ".jpg"
            : content.StartsWith((ReadOnlySpan<byte>)[0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A]) ? ".png"
            : content.Length > 12 && content.StartsWith("RIFF"u8) && content[8..].StartsWith("WEBP"u8) ? ".webp"
            : null;

        public static string ContentTypeOf(string storedName) => Path.GetExtension(storedName) switch
        {
            ".jpg" => "image/jpeg",
            ".png" => "image/png",
            ".webp" => "image/webp",
            _ => "application/octet-stream"
        };
    }

    internal static class PhotoOwner
    {
        /// <summary>Everyone may change their own photo; another user's photo needs the right to manage that user.</summary>
        public static async Task<User> GetEditableAsync(long userId, IApplicationDbContext context,
            ICurrentUserService currentUser, IPermissionService permissions, IAccessGuard guard, CancellationToken cancellationToken)
        {
            var user = await context.Users.FirstOrDefaultAsync(u => u.Id == userId, cancellationToken);
            if (userId == currentUser.UserId)
                return user is { IsActive: true } ? user : throw new UnauthorizedAccessException();

            if (currentUser.UserId is not { } actor ||
                !await permissions.HasPermissionAsync(actor, PermissionModules.UserManagement, PermissionActions.Update))
                throw new ForbiddenAccessException();
            if (user == null) throw new NotFoundException(nameof(User), userId);
            await guard.EnsureCanManageUserAsync(userId);
            return user;
        }
    }

    // ============= SET =============
    /// <summary>Returns the new photo name, which changes with every upload.</summary>
    public class SetUserPhotoCommand : IRequest<string>
    {
        public const int MaxBytes = 2 * 1024 * 1024;

        public long UserId { get; set; }
        public byte[] Content { get; set; } = [];
    }

    public class SetUserPhotoCommandValidator : AbstractValidator<SetUserPhotoCommand>
    {
        public SetUserPhotoCommandValidator()
        {
            RuleFor(x => x.Content).Must(c => c.Length <= SetUserPhotoCommand.MaxBytes).WithMessage("The photo is larger than 2 MB.");
            RuleFor(x => x.Content).Must(c => PhotoFormat.ExtensionOf(c) != null).WithMessage("Only JPG, PNG and WebP photos are allowed.");
        }
    }

    public class SetUserPhotoCommandHandler(IApplicationDbContext context, IFileStorage storage, ICurrentUserService currentUser,
        IPermissionService permissions, IAccessGuard guard) : IRequestHandler<SetUserPhotoCommand, string>
    {
        public async Task<string> Handle(SetUserPhotoCommand request, CancellationToken cancellationToken)
        {
            var user = await PhotoOwner.GetEditableAsync(request.UserId, context, currentUser, permissions, guard, cancellationToken);
            var old = user.PhotoName;
            var stored = await storage.SaveAsync(request.Content, PhotoFormat.ExtensionOf(request.Content)!, cancellationToken);
            user.PhotoName = stored;
            try
            {
                await context.SaveChangesAsync(cancellationToken);
            }
            catch
            {
                storage.Delete(stored);
                throw;
            }
            if (old != null) storage.Delete(old);
            return stored;
        }
    }

    // ============= REMOVE =============
    public class RemoveUserPhotoCommand : IRequest<bool>
    {
        public long UserId { get; set; }
    }

    public class RemoveUserPhotoCommandHandler(IApplicationDbContext context, IFileStorage storage, ICurrentUserService currentUser,
        IPermissionService permissions, IAccessGuard guard) : IRequestHandler<RemoveUserPhotoCommand, bool>
    {
        public async Task<bool> Handle(RemoveUserPhotoCommand request, CancellationToken cancellationToken)
        {
            var user = await PhotoOwner.GetEditableAsync(request.UserId, context, currentUser, permissions, guard, cancellationToken);
            if (user.PhotoName is not { } old) return true;
            user.PhotoName = null;
            await context.SaveChangesAsync(cancellationToken);
            storage.Delete(old);
            return true;
        }
    }

    // ============= VIEW =============
    public class GetUserPhotoQuery : IRequest<UserPhotoDto>
    {
        public long UserId { get; set; }
    }

    public class UserPhotoDto
    {
        public byte[] Content { get; set; } = [];
        public string ContentType { get; set; } = string.Empty;
    }

    public class GetUserPhotoQueryHandler(IApplicationDbContext context, IFileStorage storage, ICurrentUserService currentUser,
        IPermissionService permissions) : IRequestHandler<GetUserPhotoQuery, UserPhotoDto>
    {
        public async Task<UserPhotoDto> Handle(GetUserPhotoQuery request, CancellationToken cancellationToken)
        {
            if (currentUser.UserId is not { } actor) throw new UnauthorizedAccessException();
            if (actor != request.UserId &&
                !await permissions.HasPermissionAsync(actor, PermissionModules.UserManagement, PermissionActions.View))
                throw new ForbiddenAccessException();

            var name = await context.Users.Where(u => u.Id == request.UserId).Select(u => u.PhotoName).FirstOrDefaultAsync(cancellationToken);
            var content = name == null ? null : await storage.ReadAsync(name, cancellationToken);
            if (content == null) throw new NotFoundException("Photo", request.UserId);
            return new UserPhotoDto { Content = content, ContentType = PhotoFormat.ContentTypeOf(name!) };
        }
    }
}
