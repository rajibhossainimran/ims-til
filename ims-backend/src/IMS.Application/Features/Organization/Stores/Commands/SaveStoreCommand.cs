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

        /// <summary>Makes the store a zone of this sub-store.</summary>
        public long? ParentStoreId { get; set; }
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

            Store? parent = null;
            if (request.ParentStoreId != null)
            {
                parent = await _context.Stores.FirstOrDefaultAsync(s => s.Id == request.ParentStoreId, cancellationToken);
                if (parent is not { Type: StoreType.Sub, ParentStoreId: null } || parent.Id == request.Id)
                    throw new BadRequestException("A zone must belong to a sub-store that is not itself a zone.");
                if (request.Id != 0 && await _context.Stores.AnyAsync(s => s.ParentStoreId == request.Id, cancellationToken))
                    throw new BadRequestException("A sub-store that has zones cannot become a zone.");
            }

            Store store;
            var isNew = request.Id == 0;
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
                if (store.Type != StoreType.Sub)
                    throw new BadRequestException(store.Type == StoreType.Main ? "Use this form for sub-stores only; the Main Store is fixed." : "Edit projects on the Projects page.");
                if (store.Type == StoreType.Main && !request.IsActive)
                    throw new BadRequestException("The Main Store cannot be deactivated.");
                if (!request.IsActive && await _context.StockBalances.AnyAsync(b => b.StoreId == store.Id && b.Quantity > 0, cancellationToken))
                    throw new BadRequestException("A store that holds stock cannot be deactivated.");
            }

            store.Name = request.Name.Trim();
            store.DepartmentId = request.DepartmentId;
            store.IsActive = request.IsActive;
            store.ParentStoreId = parent?.Id;

            // A new zone starts with the people of its sub-store, so they see it at once.
            if (isNew && parent != null)
                foreach (var userId in await _context.UserStores.Where(u => u.StoreId == parent.Id).Select(u => u.UserId).ToListAsync(cancellationToken))
                    _context.UserStores.Add(new UserStore { UserId = userId, Store = store });
            await _context.SaveChangesAsync(cancellationToken);
            return store.Id;
        }
    }
}
