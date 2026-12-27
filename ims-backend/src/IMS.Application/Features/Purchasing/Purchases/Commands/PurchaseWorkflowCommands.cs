using IMS.Application.Common.Exceptions;
using IMS.Application.Common.Interfaces;
using IMS.Application.Features.Inventory;
using IMS.Domain.Entities.Purchasing;
using IMS.Domain.Enums;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace IMS.Application.Features.Purchasing.Purchases.Commands
{
    public class DispatchPurchaseCommand : IRequest
    {
        public long Id { get; set; }
    }

    public class DispatchPurchaseCommandHandler : IRequestHandler<DispatchPurchaseCommand>
    {
        private readonly IApplicationDbContext _context;
        private readonly ICurrentUserService _currentUser;
        private readonly PurchaseStockPoster _stock;

        public DispatchPurchaseCommandHandler(IApplicationDbContext context, ICurrentUserService currentUser, PurchaseStockPoster stock)
        {
            _context = context;
            _currentUser = currentUser;
            _stock = stock;
        }

        public async Task Handle(DispatchPurchaseCommand request, CancellationToken cancellationToken)
        {
            var purchase = await _context.Purchases.FirstOrDefaultAsync(p => p.Id == request.Id, cancellationToken)
                ?? throw new NotFoundException(nameof(Purchase), request.Id);
            if (purchase.Status != PurchaseStatus.Approved)
                throw new BadRequestException("Only an approved purchase can be dispatched.");
            await _context.ExecuteInTransactionAsync(async () =>
            {
                // Backfills purchases that were approved before the automatic final-approval posting fix.
                await _stock.PostAsync(purchase, cancellationToken);
                purchase.Status = PurchaseStatus.Dispatched;
                purchase.DispatchedAt = DateTime.UtcNow;
                purchase.DispatchedBy = _currentUser.UserId;
                purchase.Version++;
                await _context.SaveChangesAsync(cancellationToken);
                return true;
            }, cancellationToken);
        }
    }

    public class ReceivePurchaseCommand : IRequest
    {
        public long Id { get; set; }
    }

    public class ReceivePurchaseCommandHandler : IRequestHandler<ReceivePurchaseCommand>
    {
        private readonly IApplicationDbContext _context;
        private readonly ICurrentUserService _currentUser;
        private readonly PurchaseStockPoster _stock;

        public ReceivePurchaseCommandHandler(IApplicationDbContext context, ICurrentUserService currentUser, PurchaseStockPoster stock)
        {
            _context = context;
            _currentUser = currentUser;
            _stock = stock;
        }

        public async Task Handle(ReceivePurchaseCommand request, CancellationToken cancellationToken)
        {
            if (!_currentUser.IsSuperAdmin)
                throw new UnauthorizedAccessException("Only a Super Admin can receive a purchase.");
            var purchase = await _context.Purchases.FirstOrDefaultAsync(p => p.Id == request.Id, cancellationToken)
                ?? throw new NotFoundException(nameof(Purchase), request.Id);
            if (purchase.Status != PurchaseStatus.Dispatched)
                throw new BadRequestException("This purchase is not awaiting receiving.");

            await _context.ExecuteInTransactionAsync(() => ReceiveAsync(purchase, cancellationToken), cancellationToken);
        }

        private async Task<bool> ReceiveAsync(Purchase purchase, CancellationToken cancellationToken)
        {
            purchase.Status = PurchaseStatus.Received;
            purchase.ReceivedAt = DateTime.UtcNow;
            purchase.ReceivedBy = _currentUser.UserId;
            purchase.Version++;
            await _context.SaveChangesAsync(cancellationToken);
            await _stock.PostAsync(purchase, cancellationToken);
            return true;
        }
    }
}
