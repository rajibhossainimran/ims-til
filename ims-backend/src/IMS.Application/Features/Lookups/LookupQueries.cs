using IMS.Application.Common.Interfaces;
using IMS.Domain.Enums;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace IMS.Application.Features.Lookups
{
    /// <summary>
    /// Active names for dropdowns. Open to every signed-in user, so forms do not depend on management permissions;
    /// it carries no prices, stock or contact details.
    /// </summary>
    public class GetLookupsQuery : IRequest<LookupsDto>
    {
    }

    public class LookupsDto
    {
        public List<StoreLookupDto> Stores { get; set; } = new();
        public List<NamedLookupDto> Departments { get; set; } = new();
        public List<UserLookupDto> Users { get; set; } = new();
        public List<NamedLookupDto> Roles { get; set; } = new();
        public List<NamedLookupDto> Suppliers { get; set; } = new();
        public List<CategoryLookupDto> Categories { get; set; } = new();
        public List<UnitLookupDto> Units { get; set; } = new();
        public List<ItemLookupDto> Items { get; set; } = new();
    }

    public class NamedLookupDto
    {
        public long Id { get; set; }
        public string Name { get; set; } = string.Empty;
    }

    public class StoreLookupDto : NamedLookupDto
    {
        public string Code { get; set; } = string.Empty;
        public StoreType Type { get; set; }

        /// <summary>Set for a zone: the sub-store it belongs to.</summary>
        public long? ParentStoreId { get; set; }

        /// <summary>Projects only: the users its stock may be given to.</summary>
        public List<long> MemberIds { get; set; } = new();
    }

    public class UserLookupDto : NamedLookupDto
    {
        public string? DepartmentName { get; set; }
    }

    public class CategoryLookupDto : NamedLookupDto
    {
        public bool RequiresDistributionApproval { get; set; }
    }

    public class UnitLookupDto : NamedLookupDto
    {
        public bool AllowsDecimal { get; set; }
    }

    public class ItemLookupDto : NamedLookupDto
    {
        public string Sku { get; set; } = string.Empty;
        public long CategoryId { get; set; }
        public string CategoryName { get; set; } = string.Empty;
        public TrackingMode TrackingMode { get; set; }
        public bool HasExpiry { get; set; }
        public List<ItemUnitLookupDto> Units { get; set; } = new();
    }

    /// <summary>Units the item can be bought in; the base unit has factor 1.</summary>
    public class ItemUnitLookupDto : UnitLookupDto
    {
        public decimal Factor { get; set; }
    }

    public class GetLookupsQueryHandler : IRequestHandler<GetLookupsQuery, LookupsDto>
    {
        private readonly IApplicationDbContext _context;

        public GetLookupsQueryHandler(IApplicationDbContext context)
        {
            _context = context;
        }

        public async Task<LookupsDto> Handle(GetLookupsQuery request, CancellationToken cancellationToken)
        {
            var items = await _context.Items.AsNoTracking()
                .Where(i => i.IsActive)
                .OrderBy(i => i.Name)
                .Select(i => new
                {
                    Item = new ItemLookupDto
                    {
                        Id = i.Id,
                        Name = i.Name,
                        Sku = i.Sku,
                        CategoryId = i.CategoryId,
                        CategoryName = i.Category.Name,
                        TrackingMode = i.TrackingMode,
                        HasExpiry = i.HasExpiry
                    },
                    Base = new ItemUnitLookupDto { Id = i.BaseUnitId, Name = i.BaseUnit.Name, AllowsDecimal = i.BaseUnit.AllowsDecimal, Factor = 1 },
                    Alternates = i.AlternateUnits
                        .Select(u => new ItemUnitLookupDto { Id = u.UnitId, Name = u.Unit.Name, AllowsDecimal = u.Unit.AllowsDecimal, Factor = u.Factor })
                        .ToList()
                })
                .ToListAsync(cancellationToken);
            foreach (var row in items)
                row.Item.Units = [row.Base, .. row.Alternates];

            return new LookupsDto
            {
                Items = items.Select(r => r.Item).ToList(),
                Stores = await _context.Stores.AsNoTracking().Where(s => s.IsActive).OrderBy(s => s.Type).ThenBy(s => s.Name)
                    .Select(s => new StoreLookupDto
                    {
                        Id = s.Id, Name = s.Name, Code = s.Code, Type = s.Type, ParentStoreId = s.ParentStoreId,
                        MemberIds = s.Members.Select(m => m.UserId).ToList()
                    }).ToListAsync(cancellationToken),
                Departments = await _context.Departments.AsNoTracking().Where(d => d.IsActive).OrderBy(d => d.Name)
                    .Select(d => new NamedLookupDto { Id = d.Id, Name = d.Name }).ToListAsync(cancellationToken),
                Users = await _context.Users.AsNoTracking().Where(u => u.IsActive).OrderBy(u => u.Username)
                    .Select(u => new UserLookupDto { Id = u.Id, Name = u.FullName ?? u.Username, DepartmentName = u.Department != null ? u.Department.Name : null })
                    .ToListAsync(cancellationToken),
                Roles = await _context.Roles.AsNoTracking().OrderBy(r => r.Name)
                    .Select(r => new NamedLookupDto { Id = r.Id, Name = r.Name }).ToListAsync(cancellationToken),
                Suppliers = await _context.Suppliers.AsNoTracking().Where(s => s.IsActive).OrderBy(s => s.Name)
                    .Select(s => new NamedLookupDto { Id = s.Id, Name = s.Name }).ToListAsync(cancellationToken),
                Categories = await _context.Categories.AsNoTracking().Where(c => c.IsActive).OrderBy(c => c.Name)
                    .Select(c => new CategoryLookupDto { Id = c.Id, Name = c.Name, RequiresDistributionApproval = c.RequiresDistributionApproval })
                    .ToListAsync(cancellationToken),
                Units = await _context.Units.AsNoTracking().Where(u => u.IsActive).OrderBy(u => u.Name)
                    .Select(u => new UnitLookupDto { Id = u.Id, Name = u.Name, AllowsDecimal = u.AllowsDecimal }).ToListAsync(cancellationToken)
            };
        }
    }
}
