using IMS.Application.Common.Exceptions;
using IMS.Application.Common.Interfaces;
using IMS.Domain.Entities.Organization;
using IMS.Domain.Enums;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace IMS.Application.Features.Organization.Stores.Commands
{
    /// <summary>New stores are always sub-stores; the single Main Store comes from the seeder.</summary>
    public class SaveStoreCommand : SaveOrganizationUnitCommand, IRequest<long>
    {
        public long? DepartmentId { get; set; }
    }

    public class SaveStoreCommandValidator : SaveOrganizationUnitValidator<SaveStoreCommand>
    {
    }

    public class SaveStoreCommandHandler : IRequestHandler<SaveStoreCommand, long>
    {
        private readonly IApplicationDbContext _context;

        public SaveStoreCommandHandler(IApplicationDbContext context)
        {
            _context = context;
        }

        public async Task<long> Handle(SaveStoreCommand request, CancellationToken cancellationToken)
        {
            if (request.DepartmentId != null &&
                !await _context.Departments.AnyAsync(d => d.Id == request.DepartmentId, cancellationToken))
                throw new BadRequestException("Department does not exist.");

            Store store;
            if (request.Id == 0)
            {
                var code = request.NormalizedCode;
                if (await _context.Stores.AnyAsync(s => s.Code == code, cancellationToken))
                    throw new BadRequestException("Store code is already in use.");
                store = new Store { Code = code, Type = StoreType.Sub };
                _context.Stores.Add(store);
            }
            else
            {
                store = await _context.Stores.FirstOrDefaultAsync(s => s.Id == request.Id, cancellationToken)
                    ?? throw new NotFoundException(nameof(Store), request.Id);
                if (store.Type == StoreType.Main && !request.IsActive)
                    throw new BadRequestException("The Main Store cannot be deactivated.");
                if (!request.IsActive && await _context.StockBalances.AnyAsync(b => b.StoreId == store.Id && b.Quantity > 0, cancellationToken))
                    throw new BadRequestException("A store that holds stock cannot be deactivated.");
            }

            store.Name = request.Name.Trim();
            store.DepartmentId = request.DepartmentId;
            store.IsActive = request.IsActive;
            await _context.SaveChangesAsync(cancellationToken);
            return store.Id;
        }
    }
}
