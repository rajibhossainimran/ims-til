using IMS.Application.Common.Interfaces;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace IMS.Application.Features.Catalog.Units.Queries
{
    public class GetUnitsQuery : IRequest<List<UnitDto>>
    {
        public bool? IsActive { get; set; }
    }

    public class GetUnitsQueryHandler : IRequestHandler<GetUnitsQuery, List<UnitDto>>
    {
        private readonly IApplicationDbContext _context;

        public GetUnitsQueryHandler(IApplicationDbContext context)
        {
            _context = context;
        }

        public Task<List<UnitDto>> Handle(GetUnitsQuery request, CancellationToken cancellationToken) =>
            _context.Units.AsNoTracking()
                .Where(u => request.IsActive == null || u.IsActive == request.IsActive)
                .OrderBy(u => u.Name)
                .Select(u => new UnitDto
                {
                    Id = u.Id,
                    Code = u.Code,
                    Name = u.Name,
                    AllowsDecimal = u.AllowsDecimal,
                    IsActive = u.IsActive
                })
                .ToListAsync(cancellationToken);
    }
}
