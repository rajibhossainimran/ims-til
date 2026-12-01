using FluentValidation;
using IMS.Application.Common.Exceptions;
using IMS.Application.Common.Interfaces;
using IMS.Application.Features.Approvals;
using IMS.Domain.Constants;
using IMS.Domain.Entities.Transfers;
using IMS.Domain.Enums;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace IMS.Application.Features.Transfers.Commands
{
    public abstract class TransferActionCommand
    {
        public DocumentType Type { get; set; }
        public long Id { get; set; }

        /// <summary>The version the user looked at.</summary>
        public int Version { get; set; }
        public string? Remarks { get; set; }
    }

    internal static class TransferRules
    {
        public static Task<bool> NeedsApprovalAsync(
            IApplicationDbContext context, StockTransfer transfer, CancellationToken cancellationToken) =>
            context.StockTransferItems.AnyAsync(
                i => i.TransferId == transfer.Id && i.Item.Category.RequiresDistributionApproval, cancellationToken);
    }

    // ============= SUBMIT =============
    public class SubmitTransferCommand : TransferActionCommand, IRequest<bool>
    {
    }

    public class SubmitTransferCommandValidator : AbstractValidator<SubmitTransferCommand>
    {
        public SubmitTransferCommandValidator() => RuleFor(x => x.Remarks).MaximumLength(1000);
    }

    public class SubmitTransferCommandHandler : IRequestHandler<SubmitTransferCommand, bool>
    {
        private readonly IApplicationDbContext _context;
        private readonly TransferAccess _access;
        private readonly ApprovalService _approvals;

        public SubmitTransferCommandHandler(IApplicationDbContext context, TransferAccess access, ApprovalService approvals)
        {
            _context = context;
            _access = access;
            _approvals = approvals;
        }

        public async Task<bool> Handle(SubmitTransferCommand request, CancellationToken cancellationToken)
        {
            await _access.EnsureAsync(request.Type, PermissionActions.Submit);
            var transfer = await _access.LoadAsync(request.Type, request.Id, cancellationToken);
            await _access.EnsureCanActOnStoreAsync(transfer.FromStoreId, cancellationToken);
            if (!transfer.IsEditable)
                throw new BadRequestException($"A voucher in status {transfer.Status} cannot be submitted.");
            TransferAccess.EnsureVersion(transfer, request.Version);
            if (!await TransferRules.NeedsApprovalAsync(_context, transfer, cancellationToken))
                throw new BadRequestException("This voucher needs no approval and can be dispatched directly.");

            transfer.Round++;
            transfer.Status = TransferStatus.Submitted;
            transfer.SubmittedBy = _access.UserId;
            transfer.Version++;
            await _approvals.StartAsync(transfer.Type, transfer.Id, transfer.Round, request.Remarks, cancellationToken);
            await _context.SaveChangesAsync(cancellationToken);
            return true;
        }
    }

    // ============= APPROVE / RETURN / REJECT =============
    public class DecideTransferCommand : TransferActionCommand, IRequest<TransferStatus>
    {
        public ApprovalAction Action { get; set; }
    }

    public class DecideTransferCommandValidator : AbstractValidator<DecideTransferCommand>
    {
        public DecideTransferCommandValidator()
        {
            RuleFor(x => x.Action).IsInEnum().NotEqual(ApprovalAction.Submitted);
            RuleFor(x => x.Remarks).MaximumLength(1000);
            RuleFor(x => x.Remarks).NotEmpty().When(x => x.Action != ApprovalAction.Approved)
                .WithMessage("Remarks are required to return or reject.");
        }
    }

    public class DecideTransferCommandHandler : IRequestHandler<DecideTransferCommand, TransferStatus>
    {
        private readonly IApplicationDbContext _context;
        private readonly TransferAccess _access;
        private readonly ApprovalService _approvals;

        public DecideTransferCommandHandler(IApplicationDbContext context, TransferAccess access, ApprovalService approvals)
        {
            _context = context;
            _access = access;
            _approvals = approvals;
        }

        public async Task<TransferStatus> Handle(DecideTransferCommand request, CancellationToken cancellationToken)
        {
            // Who may decide comes from the approval step, not from a permission.
            var transfer = await _access.LoadAsync(request.Type, request.Id, cancellationToken);
            if (transfer.Status != TransferStatus.Submitted)
                throw new BadRequestException("This voucher is not waiting for approval.");
            TransferAccess.EnsureVersion(transfer, request.Version);

            var completed = await _approvals.DecideAsync(transfer.Type, transfer.Id, transfer.Round, request.Action,
                request.Remarks, [transfer.CreatedBy, transfer.LastEditedBy, transfer.SubmittedBy], cancellationToken);

            transfer.Version++;
            if (request.Action == ApprovalAction.Rejected) transfer.Status = TransferStatus.Rejected;
            else if (request.Action == ApprovalAction.Returned) transfer.Status = TransferStatus.Returned;
            else if (completed) transfer.Status = TransferStatus.Approved;

            await _context.SaveChangesAsync(cancellationToken);
            return transfer.Status;
        }
    }

    // ============= CANCEL =============
    public class CancelTransferCommand : TransferActionCommand, IRequest<bool>
    {
    }

    public class CancelTransferCommandHandler : IRequestHandler<CancelTransferCommand, bool>
    {
        private readonly IApplicationDbContext _context;
        private readonly TransferAccess _access;

        public CancelTransferCommandHandler(IApplicationDbContext context, TransferAccess access)
        {
            _context = context;
            _access = access;
        }

        public async Task<bool> Handle(CancelTransferCommand request, CancellationToken cancellationToken)
        {
            await _access.EnsureAsync(request.Type, PermissionActions.Delete);
            var transfer = await _access.LoadAsync(request.Type, request.Id, cancellationToken);
            await _access.EnsureCanActOnStoreAsync(transfer.FromStoreId, cancellationToken);
            if (!transfer.IsEditable && transfer.Status != TransferStatus.Approved)
                throw new BadRequestException($"A voucher in status {transfer.Status} cannot be cancelled.");
            TransferAccess.EnsureVersion(transfer, request.Version);

            transfer.Status = TransferStatus.Cancelled;
            transfer.Version++;
            await _context.SaveChangesAsync(cancellationToken);
            return true;
        }
    }

    // ============= DISPATCH =============
    public class DispatchTransferCommand : TransferActionCommand, IRequest<bool>
    {
    }

    public class DispatchTransferCommandHandler : IRequestHandler<DispatchTransferCommand, bool>
    {
        private readonly IApplicationDbContext _context;
        private readonly TransferAccess _access;
        private readonly IStockPostingService _posting;

        public DispatchTransferCommandHandler(IApplicationDbContext context, TransferAccess access, IStockPostingService posting)
        {
            _context = context;
            _access = access;
            _posting = posting;
        }

        public Task<bool> Handle(DispatchTransferCommand request, CancellationToken cancellationToken) =>
            _context.ExecuteInTransactionAsync(() => DispatchAsync(request, cancellationToken), cancellationToken);

        private async Task<bool> DispatchAsync(DispatchTransferCommand request, CancellationToken cancellationToken)
        {
            await _access.EnsureAsync(request.Type, PermissionActions.Dispatch);
            var transfer = await _access.LoadAsync(request.Type, request.Id, cancellationToken);
            await _access.EnsureCanActOnStoreAsync(transfer.FromStoreId, cancellationToken);
            if (!transfer.IsEditable && transfer.Status != TransferStatus.Approved)
                throw new BadRequestException($"A voucher in status {transfer.Status} cannot be dispatched.");
            TransferAccess.EnsureVersion(transfer, request.Version);

            // Checked again here: an item may have moved to another category since the draft.
            if (transfer.Status != TransferStatus.Approved &&
                await TransferRules.NeedsApprovalAsync(_context, transfer, cancellationToken))
                throw new BadRequestException("This voucher contains items that need approval before dispatch.");
            if (transfer.ToStoreId != null &&
                !await _context.Stores.AnyAsync(s => s.Id == transfer.ToStoreId && s.IsActive, cancellationToken))
                throw new BadRequestException("The recipient sub-store is inactive.");

            transfer.Status = TransferStatus.Dispatched;
            transfer.DispatchedAt = DateTime.UtcNow;
            transfer.DispatchedBy = _access.UserId;
            transfer.Version++;
            await _context.SaveChangesAsync(cancellationToken);

            var type = transfer.Type == DocumentType.StockIssue ? StockMovementType.IssueOut : StockMovementType.DistributionOut;
            await _posting.PostAsync(transfer.Items.Select(i => new StockMovement(transfer.FromStoreId, i.LotId,
                StockCondition.Good, type, -i.Quantity, i.Id, transfer.VoucherNo)).ToList(), cancellationToken);
            foreach (var item in transfer.Items.OrderBy(i => i.LotId))
                await _access.MoveSerialsAsync(item.LotId, item.SerialNumbers, transfer.FromStoreId, StockCondition.Good,
                    null, StockCondition.Good, cancellationToken);
            return true;
        }
    }
}
