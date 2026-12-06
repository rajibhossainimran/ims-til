using FluentValidation;
using IMS.Application.Common.Exceptions;
using IMS.Application.Common.Interfaces;
using IMS.Application.Features.Organization;
using IMS.Domain.Entities.Organization;
using IMS.Domain.Enums;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace IMS.Application.Features.Projects
{
    /// <summary>
    /// A project keeps its own stock, apart from the Main Store: it is a store of type Project. Purchases made for the
    /// project add to it, and it is distributed only to the users assigned to the project.
    /// </summary>
    public class ProjectDto
    {
        public long Id { get; set; }
        public string Code { get; set; } = string.Empty;
        public string Name { get; set; } = string.Empty;
        public bool IsActive { get; set; }
        public List<ProjectMemberDto> Members { get; set; } = new();
        public int ItemCount { get; set; }

        /// <summary>Value of the good and reserved stock, each lot at its own price.</summary>
        public decimal StockValue { get; set; }
    }

    public class ProjectMemberDto
    {
        public long Id { get; set; }
        public string Name { get; set; } = string.Empty;
        public string? DepartmentName { get; set; }
        public bool IsActive { get; set; }
    }

    // ============= LIST =============
    public class GetProjectsQuery : IRequest<List<ProjectDto>>
    {
        public bool? IsActive { get; set; }
    }

    public class GetProjectsQueryHandler : IRequestHandler<GetProjectsQuery, List<ProjectDto>>
    {
        private readonly IApplicationDbContext _context;

        public GetProjectsQueryHandler(IApplicationDbContext context)
        {
            _context = context;
        }

        public Task<List<ProjectDto>> Handle(GetProjectsQuery request, CancellationToken cancellationToken) =>
            _context.Stores.AsNoTracking()
                .Where(s => s.Type == StoreType.Project && (request.IsActive == null || s.IsActive == request.IsActive))
                .OrderByDescending(s => s.IsActive).ThenBy(s => s.Name)
                .Select(s => new ProjectDto
                {
                    Id = s.Id,
                    Code = s.Code,
                    Name = s.Name,
                    IsActive = s.IsActive,
                    Members = s.Members.OrderBy(m => m.User.FullName ?? m.User.Username).Select(m => new ProjectMemberDto
                    {
                        Id = m.UserId,
                        Name = m.User.FullName ?? m.User.Username,
                        DepartmentName = m.User.Department != null ? m.User.Department.Name : null,
                        IsActive = m.User.IsActive
                    }).ToList(),
                    ItemCount = _context.StockBalances.Where(b => b.StoreId == s.Id && b.Quantity > 0).Select(b => b.Lot.ItemId).Distinct().Count(),
                    StockValue = _context.StockBalances.Where(b => b.StoreId == s.Id && b.Condition != StockCondition.Damaged)
                        .Sum(b => b.Quantity * b.Lot.UnitCost)
                })
                .ToListAsync(cancellationToken);
    }

    // ============= SAVE =============
    /// <summary>Create when Id is 0, otherwise update. The member list replaces the old one.</summary>
    public class SaveProjectCommand : SaveOrganizationUnitCommand, IRequest<long>
    {
        public List<long> MemberIds { get; set; } = new();
    }

    public class SaveProjectCommandValidator : SaveOrganizationUnitValidator<SaveProjectCommand>
    {
        public SaveProjectCommandValidator()
        {
            RuleFor(x => x.MemberIds).NotNull().Must(m => m == null || m.Count <= 1000).WithMessage("At most 1000 members are allowed.");
        }
    }

    public class SaveProjectCommandHandler : IRequestHandler<SaveProjectCommand, long>
    {
        private readonly IApplicationDbContext _context;

        public SaveProjectCommandHandler(IApplicationDbContext context)
        {
            _context = context;
        }

        public async Task<long> Handle(SaveProjectCommand request, CancellationToken cancellationToken)
        {
            var memberIds = request.MemberIds.Distinct().ToList();
            if (await _context.Users.CountAsync(u => memberIds.Contains(u.Id), cancellationToken) != memberIds.Count)
                throw new BadRequestException("A selected user does not exist.");

            Store project;
            if (request.Id == 0)
            {
                var code = request.NormalizedCode;
                if (await _context.Stores.AnyAsync(s => s.Code == code, cancellationToken))
                    throw new BadRequestException("This code is already used by a store or project.");
                project = new Store { Code = code, Type = StoreType.Project };
                _context.Stores.Add(project);
            }
            else
            {
                project = await _context.Stores.Include(s => s.Members)
                    .FirstOrDefaultAsync(s => s.Id == request.Id && s.Type == StoreType.Project, cancellationToken)
                    ?? throw new NotFoundException("Project", request.Id);
                if (!request.IsActive && project.IsActive &&
                    await _context.StockBalances.AnyAsync(b => b.StoreId == project.Id && b.Quantity > 0, cancellationToken))
                    throw new BadRequestException("A project that still holds stock cannot be closed.");
            }

            project.Name = request.Name.Trim();
            project.IsActive = request.IsActive;
            foreach (var member in project.Members.Where(m => !memberIds.Contains(m.UserId)).ToList())
                project.Members.Remove(member);
            foreach (var userId in memberIds.Except(project.Members.Select(m => m.UserId)).ToList())
                project.Members.Add(new ProjectMember { UserId = userId });

            await _context.SaveChangesAsync(cancellationToken);
            return project.Id;
        }
    }
}
