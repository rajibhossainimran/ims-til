using IMS.Application.Common.Interfaces;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace IMS.Application.Features.Catalog.Brands.Queries
{
    public class GetBrandsQuery : IRequest<List<BrandDto>>
    {
        public bool? IsActive { get; set; }
    }

    public class GetBrandsQueryHandler : IRequestHandler<GetBrandsQuery, List<BrandDto>>
    {
        private readonly IApplicationDbContext _context;
        public GetBrandsQueryHandler(IApplicationDbContext context) => _context = context;

        public Task<List<BrandDto>> Handle(GetBrandsQuery request, CancellationToken cancellationToken) =>
            _context.Brands.AsNoTracking()
                .Where(b => request.IsActive == null || b.IsActive == request.IsActive)
                .OrderBy(b => b.Name)
                .Select(b => new BrandDto { Id = b.Id, Name = b.Name, IsActive = b.IsActive })
                .ToListAsync(cancellationToken);
    }
}
