using FluentValidation;
using IMS.Application.Common.Exceptions;
using IMS.Application.Common.Interfaces;
using IMS.Application.Features.Approvals;
using IMS.Application.Features.Inventory;
using IMS.Domain.Entities.Purchasing;
using IMS.Domain.Enums;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace IMS.Application.Features.Purchasing.PurchaseApprovals.Commands
{
    // ============= SUBMIT =============
    public class SubmitPurchaseCommand : IRequest<bool>
    {
        public long Id { get; set; }
        public string? Remarks { get; set; }
    }

    public class SubmitPurchaseCommandValidator : AbstractValidator<SubmitPurchaseCommand>
    {
        public SubmitPurchaseCommandValidator() => RuleFor(x => x.Remarks).MaximumLength(1000);
    }

    public class SubmitPurchaseCommandHandler : IRequestHandler<SubmitPurchaseCommand, bool>
    {
        private readonly IApplicationDbContext _context;
        private readonly ICurrentUserService _currentUser;
        private readonly ApprovalService _approvals;

        public SubmitPurchaseCommandHandler(
            IApplicationDbContext context, ICurrentUserService currentUser, ApprovalService approvals)
        {
            _context = context;
            _currentUser = currentUser;
            _approvals = approvals;
        }

        public async Task<bool> Handle(SubmitPurchaseCommand request, CancellationToken cancellationToken)
        {
            var purchase = await _context.Purchases
                .FirstOrDefaultAsync(p => p.Id == request.Id, cancellationToken)
                ?? throw new NotFoundException(nameof(Purchase), request.Id);
            if (!purchase.IsEditable)
                throw new BadRequestException($"A purchase in status {purchase.Status} cannot be submitted.");

            purchase.Round++;
            purchase.Status = PurchaseStatus.Submitted;
            purchase.SubmittedBy = _currentUser.UserId;
            purchase.Version++;
            await _approvals.StartAsync(DocumentType.Purchase, purchase.Id, purchase.Round, request.Remarks, cancellationToken);
            await _context.SaveChangesAsync(cancellationToken);
            return true;
        }
    }

    // ============= APPROVE / RETURN / REJECT =============
    public class DecidePurchaseCommand : IRequest<PurchaseStatus>
    {
        public long Id { get; set; }

        /// <summary>The version the approver looked at; an edited and resubmitted purchase must be read again.</summary>
        public int Version { get; set; }
        public ApprovalAction Action { get; set; }
        public string? Remarks { get; set; }
    }

    public class DecidePurchaseCommandValidator : AbstractValidator<DecidePurchaseCommand>
    {
        public DecidePurchaseCommandValidator()
        {
            RuleFor(x => x.Action).IsInEnum().NotEqual(ApprovalAction.Submitted);
            RuleFor(x => x.Remarks).MaximumLength(1000);
            RuleFor(x => x.Remarks).NotEmpty().When(x => x.Action != ApprovalAction.Approved)
                .WithMessage("Remarks are required to return or reject.");
        }
    }

    public class DecidePurchaseCommandHandler : IRequestHandler<DecidePurchaseCommand, PurchaseStatus>
    {
        private readonly IApplicationDbContext _context;
        private readonly ApprovalService _approvals;
        private readonly PurchaseStockPoster _stock;

        public DecidePurchaseCommandHandler(IApplicationDbContext context, ApprovalService approvals, PurchaseStockPoster stock)
        {
            _context = context;
            _approvals = approvals;
            _stock = stock;
        }

        // The approval and the stock it creates are saved together or not at all.
        public Task<PurchaseStatus> Handle(DecidePurchaseCommand request, CancellationToken cancellationToken) =>
            _context.ExecuteInTransactionAsync(() => DecideAsync(request, cancellationToken), cancellationToken);

        private async Task<PurchaseStatus> DecideAsync(DecidePurchaseCommand request, CancellationToken cancellationToken)
        {
            var purchase = await _context.Purchases.FirstOrDefaultAsync(p => p.Id == request.Id, cancellationToken)
                ?? throw new NotFoundException(nameof(Purchase), request.Id);
            if (purchase.Status != PurchaseStatus.Submitted)
                throw new BadRequestException("This purchase is not waiting for approval.");
            if (purchase.Version != request.Version)
                throw new BadRequestException("The purchase has changed. Please reload and try again.");

            var completed = await _approvals.DecideAsync(DocumentType.Purchase, purchase.Id, purchase.Round, request.Action,
                request.Remarks, [purchase.CreatedBy, purchase.LastEditedBy, purchase.SubmittedBy], cancellationToken);

            purchase.Version++;
            if (request.Action == ApprovalAction.Rejected)
                purchase.Status = PurchaseStatus.Rejected;
            else if (request.Action == ApprovalAction.Returned)
                purchase.Status = PurchaseStatus.Returned;
            else if (completed)
            {
                purchase.Status = PurchaseStatus.Approved;
                purchase.ApprovedAt = DateTime.UtcNow;
            }

            await _context.SaveChangesAsync(cancellationToken);
            if (purchase.Status == PurchaseStatus.Approved)
                await _stock.PostAsync(purchase, cancellationToken);
            return purchase.Status;
        }
    }
}
