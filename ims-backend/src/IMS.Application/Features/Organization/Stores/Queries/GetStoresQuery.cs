using IMS.Application.Common.Interfaces;
using IMS.Domain.Enums;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace IMS.Application.Features.Organization.Stores.Queries
{
    public class GetStoresQuery : IRequest<List<StoreDto>>
    {
        public StoreType? Type { get; set; }
        public bool? IsActive { get; set; }
    }

    public class GetStoresQueryHandler : IRequestHandler<GetStoresQuery, List<StoreDto>>
    {
        private readonly IApplicationDbContext _context;

        public GetStoresQueryHandler(IApplicationDbContext context)
        {
            _context = context;
        }

        public Task<List<StoreDto>> Handle(GetStoresQuery request, CancellationToken cancellationToken) =>
            _context.Stores.AsNoTracking()
                // Projects have their own page, so they are listed only when asked for.
                .Where(s => request.Type == null ? s.Type != StoreType.Project : s.Type == request.Type)
                .Where(s => request.IsActive == null || s.IsActive == request.IsActive)
                .OrderBy(s => s.Type).ThenBy(s => s.ParentStoreId != null ? s.ParentStore!.Name : s.Name)
                .ThenBy(s => s.ParentStoreId != null).ThenBy(s => s.Code)
                .Select(s => new StoreDto
                {
                    Id = s.Id,
                    Code = s.Code,
                    Name = s.Name,
                    Type = s.Type,
                    IsActive = s.IsActive,
                    DepartmentId = s.DepartmentId,
                    DepartmentName = s.Department != null ? s.Department.Name : null,
                    ParentStoreId = s.ParentStoreId,
                    ParentStoreName = s.ParentStore != null ? s.ParentStore.Name : null,
                    ZoneCount = s.Zones.Count
                })
                .ToListAsync(cancellationToken);
    }
}
