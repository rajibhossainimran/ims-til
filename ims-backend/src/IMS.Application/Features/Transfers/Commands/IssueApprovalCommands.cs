using FluentValidation;
using IMS.Application.Common.Exceptions;
using IMS.Application.Common.Interfaces;
using IMS.Application.Contracts.Identity;
using IMS.Domain.Constants;
using IMS.Domain.Entities.Approvals;
using IMS.Domain.Entities.Transfers;
using IMS.Domain.Enums;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace IMS.Application.Features.Transfers.Commands
{
    /// <summary>
    /// Stock issue approval: Active lines wait, reserved in the Main Store, for the one approver the issuer chose from
    /// the approver list. The other lines leave at dispatch. Approved lines leave at once; rejected lines go back to stock.
    /// </summary>
    internal static class IssueApproval
    {
        /// <summary>Lines whose category needs approval before they leave the Main Store.</summary>
        public static Task<List<long>> ApprovalLinesAsync(IApplicationDbContext context, long transferId, CancellationToken cancellationToken) =>
            context.StockTransferItems.Where(i => i.TransferId == transferId && i.Item.Category.RequiresDistributionApproval)
                .Select(i => i.Id).ToListAsync(cancellationToken);

        /// <summary>The approver must be on the list, active, and not the person asking.</summary>
        public static async Task EnsureApproverAsync(IApplicationDbContext context, long? approverId, long askedBy, CancellationToken cancellationToken)
        {
            if (approverId == null)
                throw new BadRequestException("This voucher has Active items. Choose who approves them.");
            if (approverId == askedBy)
                throw new BadRequestException("You cannot be the approver of your own voucher.");
            if (!await context.ApprovalApprovers.AnyAsync(a => a.DocumentType == DocumentType.StockIssue && a.UserId == approverId
                    && a.User.IsActive, cancellationToken))
                throw new BadRequestException("The chosen approver is not on the approver list. Choose another one.");
        }

        public static void AddHistory(IApplicationDbContext context, StockTransfer transfer, ApprovalAction action, long userId,
            string userName, string? remarks) =>
            context.ApprovalHistories.Add(new ApprovalHistory
            {
                DocumentType = DocumentType.StockIssue,
                DocumentId = transfer.Id,
                Round = transfer.Round,
                Action = action,
                UserId = userId,
                UserName = userName,
                Remarks = string.IsNullOrWhiteSpace(remarks) ? null : remarks.Trim(),
                ActedAt = DateTime.UtcNow
            });
    }

    // ============= APPROVER LIST =============
    public class ApproverDto
    {
        public long UserId { get; set; }
        public string Name { get; set; } = string.Empty;
        public string? Roles { get; set; }
    }

    /// <summary>The people a stock issue's Active lines can be sent to.</summary>
    public class GetIssueApproversQuery : IRequest<List<ApproverDto>>
    {
    }

    public class GetIssueApproversQueryHandler(IApplicationDbContext context) : IRequestHandler<GetIssueApproversQuery, List<ApproverDto>>
    {
        public Task<List<ApproverDto>> Handle(GetIssueApproversQuery request, CancellationToken cancellationToken) =>
            context.ApprovalApprovers.AsNoTracking()
                .Where(a => a.DocumentType == DocumentType.StockIssue && a.User.IsActive)
                .OrderBy(a => a.User.FullName ?? a.User.Username)
                .Select(a => new ApproverDto
                {
                    UserId = a.UserId,
                    Name = a.User.FullName ?? a.User.Username,
                    Roles = string.Join(", ", a.User.UserRoles.Select(r => r.Role.Name))
                })
                .ToListAsync(cancellationToken);
    }

    public class SetIssueApproversCommand : IRequest<bool>
    {
        public List<long> UserIds { get; set; } = new();
    }

    public class SetIssueApproversCommandValidator : AbstractValidator<SetIssueApproversCommand>
    {
        public SetIssueApproversCommandValidator() =>
            RuleFor(x => x.UserIds).NotNull().Must(ids => ids == null || (ids.Count <= 50 && ids.Distinct().Count() == ids.Count))
                .WithMessage("Choose at most 50 different people.");
    }

    public class SetIssueApproversCommandHandler(IApplicationDbContext context, IPermissionService permissions)
        : IRequestHandler<SetIssueApproversCommand, bool>
    {
        public async Task<bool> Handle(SetIssueApproversCommand request, CancellationToken cancellationToken)
        {
            var users = await context.Users.Where(u => request.UserIds.Contains(u.Id) && u.IsActive)
                .Select(u => new { u.Id, Name = u.FullName ?? u.Username }).ToListAsync(cancellationToken);
            if (users.Count != request.UserIds.Count)
                throw new BadRequestException("One or more users do not exist or are inactive.");
            // An approver who cannot open the voucher would leave it stuck.
            foreach (var user in users)
                if (!await permissions.HasPermissionAsync(user.Id, PermissionModules.StockIssue, PermissionActions.View))
                    throw new BadRequestException($"{user.Name} needs the permission STOCK_ISSUE.VIEW to approve.");

            var existing = await context.ApprovalApprovers.Where(a => a.DocumentType == DocumentType.StockIssue).ToListAsync(cancellationToken);
            context.ApprovalApprovers.RemoveRange(existing.Where(a => !request.UserIds.Contains(a.UserId)));
            context.ApprovalApprovers.AddRange(request.UserIds.Where(id => existing.All(a => a.UserId != id))
                .Select(id => new ApprovalApprover { DocumentType = DocumentType.StockIssue, UserId = id }));
            await context.SaveChangesAsync(cancellationToken);
            return true;
        }
    }

    // ============= APPROVE OR REJECT THE WAITING LINES =============
    public class DecideIssueLinesCommand : IRequest<TransferStatus>
    {
        public long Id { get; set; }
        public int Version { get; set; }
        public bool Approve { get; set; }
        public string? Remarks { get; set; }
    }

    public class DecideIssueLinesCommandValidator : AbstractValidator<DecideIssueLinesCommand>
    {
        public DecideIssueLinesCommandValidator()
        {
            RuleFor(x => x.Remarks).MaximumLength(1000);
            RuleFor(x => x.Remarks).NotEmpty().When(x => !x.Approve).WithMessage("Remarks are required to reject.");
        }
    }

    public class DecideIssueLinesCommandHandler(IApplicationDbContext context, TransferAccess access, IStockPostingService posting,
        IPermissionService permissions) : IRequestHandler<DecideIssueLinesCommand, TransferStatus>
    {
        public Task<TransferStatus> Handle(DecideIssueLinesCommand request, CancellationToken cancellationToken) =>
            context.ExecuteInTransactionAsync(() => DecideAsync(request, cancellationToken), cancellationToken);

        private async Task<TransferStatus> DecideAsync(DecideIssueLinesCommand request, CancellationToken cancellationToken)
        {
            var userId = access.UserId;
            var transfer = await access.LoadAsync(DocumentType.StockIssue, request.Id, cancellationToken);
            var waiting = transfer.Items.Where(i => i.Approval == LineApproval.Pending).OrderBy(i => i.LotId).ToList();
            if (waiting.Count == 0)
                throw new BadRequestException("Nothing on this voucher is waiting for approval.");
            TransferAccess.EnsureVersion(transfer, request.Version);

            // Only the chosen approver decides; a super admin can step in when that person is away.
            if (transfer.ApproverId != userId && !(await permissions.GetPermissionsAsync(userId)).IsSuperAdmin)
                throw new ForbiddenAccessException("This voucher is waiting for another approver.");
            if (userId == transfer.CreatedBy || userId == transfer.LastEditedBy || userId == transfer.DispatchedBy)
                throw new ForbiddenAccessException("You cannot decide on a voucher you prepared or dispatched.");

            var movements = new List<StockMovement>();
            foreach (var line in waiting)
            {
                line.Approval = request.Approve ? LineApproval.Approved : LineApproval.Rejected;
                movements.Add(new StockMovement(transfer.FromStoreId, line.LotId, StockCondition.Reserved,
                    request.Approve ? StockMovementType.IssueOut : StockMovementType.ReservationReleased, -line.Quantity, line.Id, transfer.VoucherNo));
                if (!request.Approve)
                    movements.Add(new StockMovement(transfer.FromStoreId, line.LotId, StockCondition.Good,
                        StockMovementType.ReservationReleased, line.Quantity, line.Id, transfer.VoucherNo, request.Remarks));
            }
            transfer.RefreshDeliveryStatus();
            transfer.Version++;

            var name = await context.Users.Where(u => u.Id == userId).Select(u => u.FullName ?? u.Username).SingleAsync(cancellationToken);
            IssueApproval.AddHistory(context, transfer, request.Approve ? ApprovalAction.Approved : ApprovalAction.Rejected, userId, name, request.Remarks);
            await context.SaveChangesAsync(cancellationToken);
            await posting.PostAsync(movements, cancellationToken);

            foreach (var line in waiting)
                await access.MoveSerialsAsync(line.LotId, line.SerialNumbers, transfer.FromStoreId, StockCondition.Reserved,
                    request.Approve ? null : transfer.FromStoreId, StockCondition.Good, cancellationToken);
            return transfer.Status;
        }
    }
}
