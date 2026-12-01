using FluentValidation;
using IMS.Application.Common.Exceptions;
using IMS.Application.Common.Interfaces;
using IMS.Domain.Entities.Purchasing;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace IMS.Application.Features.Purchasing.Suppliers
{
    public class SupplierDto
    {
        public long Id { get; set; }
        public string Name { get; set; } = string.Empty;
        public string? ContactPerson { get; set; }
        public string? Phone { get; set; }
        public string? Email { get; set; }
        public string? Address { get; set; }
        public bool IsActive { get; set; }
    }

    // ============= LIST =============
    public class GetSuppliersQuery : IRequest<List<SupplierDto>>
    {
        public bool? IsActive { get; set; }
        public string? Search { get; set; }
    }

    public class GetSuppliersQueryHandler : IRequestHandler<GetSuppliersQuery, List<SupplierDto>>
    {
        private readonly IApplicationDbContext _context;

        public GetSuppliersQueryHandler(IApplicationDbContext context)
        {
            _context = context;
        }

        public Task<List<SupplierDto>> Handle(GetSuppliersQuery request, CancellationToken cancellationToken)
        {
            var search = request.Search?.Trim().ToLower();
            return _context.Suppliers.AsNoTracking()
                .Where(s => request.IsActive == null || s.IsActive == request.IsActive)
                .Where(s => string.IsNullOrEmpty(search) || s.Name.ToLower().Contains(search))
                .OrderBy(s => s.Name)
                .Select(s => new SupplierDto
                {
                    Id = s.Id,
                    Name = s.Name,
                    ContactPerson = s.ContactPerson,
                    Phone = s.Phone,
                    Email = s.Email,
                    Address = s.Address,
                    IsActive = s.IsActive
                })
                .ToListAsync(cancellationToken);
        }
    }

    // ============= SAVE (create when Id is 0) =============
    public class SaveSupplierCommand : SupplierDto, IRequest<long>
    {
        public SaveSupplierCommand() => IsActive = true;
    }

    public class SaveSupplierCommandValidator : AbstractValidator<SaveSupplierCommand>
    {
        public SaveSupplierCommandValidator()
        {
            RuleFor(x => x.Name).NotEmpty().MaximumLength(200);
            RuleFor(x => x.ContactPerson).MaximumLength(200);
            RuleFor(x => x.Phone).MaximumLength(30);
            RuleFor(x => x.Email).EmailAddress().MaximumLength(200).When(x => !string.IsNullOrWhiteSpace(x.Email));
            RuleFor(x => x.Address).MaximumLength(500);
        }
    }

    public class SaveSupplierCommandHandler : IRequestHandler<SaveSupplierCommand, long>
    {
        private readonly IApplicationDbContext _context;

        public SaveSupplierCommandHandler(IApplicationDbContext context)
        {
            _context = context;
        }

        public async Task<long> Handle(SaveSupplierCommand request, CancellationToken cancellationToken)
        {
            var name = request.Name.Trim();
            if (await _context.Suppliers.AnyAsync(s => s.Name.ToLower() == name.ToLower() && s.Id != request.Id, cancellationToken))
                throw new BadRequestException("Supplier name is already in use.");

            Supplier supplier;
            if (request.Id == 0)
            {
                supplier = new Supplier();
                _context.Suppliers.Add(supplier);
            }
            else
            {
                supplier = await _context.Suppliers.FirstOrDefaultAsync(s => s.Id == request.Id, cancellationToken)
                    ?? throw new NotFoundException(nameof(Supplier), request.Id);
            }

            supplier.Name = name;
            supplier.ContactPerson = request.ContactPerson?.Trim();
            supplier.Phone = request.Phone?.Trim();
            supplier.Email = request.Email?.Trim();
            supplier.Address = request.Address?.Trim();
            supplier.IsActive = request.IsActive;
            await _context.SaveChangesAsync(cancellationToken);
            return supplier.Id;
        }
    }

    // ============= DELETE =============
    public class DeleteSupplierCommand : IRequest<bool>
    {
        public long Id { get; set; }
    }

    public class DeleteSupplierCommandHandler : IRequestHandler<DeleteSupplierCommand, bool>
    {
        private readonly IApplicationDbContext _context;

        public DeleteSupplierCommandHandler(IApplicationDbContext context)
        {
            _context = context;
        }

        public async Task<bool> Handle(DeleteSupplierCommand request, CancellationToken cancellationToken)
        {
            var supplier = await _context.Suppliers.FirstOrDefaultAsync(s => s.Id == request.Id, cancellationToken)
                ?? throw new NotFoundException(nameof(Supplier), request.Id);
            if (await _context.Purchases.AnyAsync(p => p.SupplierId == supplier.Id, cancellationToken))
                throw new BadRequestException("Supplier has purchases. Deactivate it instead.");

            _context.Suppliers.Remove(supplier);
            await _context.SaveChangesAsync(cancellationToken);
            return true;
        }
    }
}
