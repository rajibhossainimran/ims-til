using System.Linq.Expressions;
using FluentValidation;
using IMS.Application.Common.Exceptions;
using IMS.Application.Common.Interfaces;
using IMS.Application.Common.Models;
using IMS.Domain.Entities.Identity;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace IMS.Application.Features.Identity.Users.Queries
{
    // ============= LIST =============
    public class GetUsersQuery : IRequest<PaginatedList<UserDto>>
    {
        public string? Search { get; set; }
        public bool? IsActive { get; set; }
        public bool OnlineOnly { get; set; }

        /// <summary>Users assigned to this store.</summary>
        public long? StoreId { get; set; }
        public int PageNumber { get; set; } = 1;
        public int PageSize { get; set; } = 20;
    }

    public class GetUsersQueryValidator : AbstractValidator<GetUsersQuery>
    {
        public GetUsersQueryValidator()
        {
            RuleFor(x => x.PageNumber).InclusiveBetween(1, 1_000_000);
            RuleFor(x => x.PageSize).InclusiveBetween(1, 200);
        }
    }

    public class GetUsersQueryHandler : IRequestHandler<GetUsersQuery, PaginatedList<UserDto>>
    {
        private readonly IApplicationDbContext _context;

        public GetUsersQueryHandler(IApplicationDbContext context)
        {
            _context = context;
        }

        public async Task<PaginatedList<UserDto>> Handle(GetUsersQuery request, CancellationToken cancellationToken)
        {
            var query = _context.Users.AsNoTracking();
            if (request.IsActive != null)
                query = query.Where(u => u.IsActive == request.IsActive);
            if (request.StoreId != null)
                query = query.Where(u => u.UserStores.Any(s => s.StoreId == request.StoreId));
            if (request.OnlineOnly)
                query = query.Where(UserProjection.IsOnline(UserProjection.OnlineSince));
            if (!string.IsNullOrWhiteSpace(request.Search))
            {
                var search = request.Search.Trim().ToLower();
                query = query.Where(u => u.Username.Contains(search)
                    || (u.FullName != null && u.FullName.ToLower().Contains(search))
                    || (u.Email != null && u.Email.Contains(search)));
            }

            var total = await query.CountAsync(cancellationToken);
            var items = await query
                .OrderBy(u => u.Username)
                .Skip((request.PageNumber - 1) * request.PageSize)
                .Take(request.PageSize)
                .Select(UserProjection.ToDto(UserProjection.OnlineSince))
                .ToListAsync(cancellationToken);
            return new PaginatedList<UserDto>(items, total, request.PageNumber, request.PageSize);
        }
    }

    // ============= BY ID =============
    public class GetUserByIdQuery : IRequest<UserDto>
    {
        public long Id { get; set; }
    }

    public class GetUserByIdQueryHandler : IRequestHandler<GetUserByIdQuery, UserDto>
    {
        private readonly IApplicationDbContext _context;

        public GetUserByIdQueryHandler(IApplicationDbContext context)
        {
            _context = context;
        }

        public async Task<UserDto> Handle(GetUserByIdQuery request, CancellationToken cancellationToken) =>
            await _context.Users.AsNoTracking()
                .Where(u => u.Id == request.Id)
                .Select(UserProjection.ToDto(UserProjection.OnlineSince))
                .FirstOrDefaultAsync(cancellationToken) ?? throw new NotFoundException(nameof(User), request.Id);
    }

    internal static class UserProjection
    {
        /// <summary>Pages report every minute; a little slack for slow or sleeping browser tabs.</summary>
        public static DateTime OnlineSince => DateTime.UtcNow.AddMinutes(-3);

        public static Expression<Func<User, bool>> IsOnline(DateTime since) =>
            u => u.IsActive && u.IsSignedIn && u.LastSeenAt >= since;

        public static Expression<Func<User, UserDto>> ToDto(DateTime since) => u => new UserDto
        {
            Id = u.Id,
            Username = u.Username,
            FullName = u.FullName,
            Email = u.Email,
            Mobile = u.Mobile,
            Photo = u.PhotoName,
            IsActive = u.IsActive,
            DepartmentId = u.DepartmentId,
            DepartmentName = u.Department != null ? u.Department.Name : null,
            LastLoginAt = u.LastLoginAt,
            LastSeenAt = u.LastSeenAt,
            IsOnline = u.IsActive && u.IsSignedIn && u.LastSeenAt >= since,
            CreatedAt = u.CreatedAt,
            Roles = u.UserRoles.Select(r => new LookupDto { Id = r.RoleId, Name = r.Role.Name }).ToList(),
            Stores = u.UserStores.Select(s => new LookupDto { Id = s.StoreId, Name = s.Store.Name }).ToList()
        };
    }
}
