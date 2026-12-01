using IMS.Application.Common.Interfaces;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace IMS.Application.Features.Organization.Departments.Queries
{
    public class GetDepartmentsQuery : IRequest<List<DepartmentDto>>
    {
        public bool? IsActive { get; set; }
    }

    public class GetDepartmentsQueryHandler : IRequestHandler<GetDepartmentsQuery, List<DepartmentDto>>
    {
        private readonly IApplicationDbContext _context;

        public GetDepartmentsQueryHandler(IApplicationDbContext context)
        {
            _context = context;
        }

        public Task<List<DepartmentDto>> Handle(GetDepartmentsQuery request, CancellationToken cancellationToken) =>
            _context.Departments.AsNoTracking()
                .Where(d => request.IsActive == null || d.IsActive == request.IsActive)
                .OrderBy(d => d.Name)
                .Select(d => new DepartmentDto { Id = d.Id, Code = d.Code, Name = d.Name, IsActive = d.IsActive })
                .ToListAsync(cancellationToken);
    }
}
