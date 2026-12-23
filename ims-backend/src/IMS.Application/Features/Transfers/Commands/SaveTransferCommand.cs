using FluentValidation;
using IMS.Application.Common.Exceptions;
using IMS.Application.Common.Interfaces;
using IMS.Domain.Constants;
using IMS.Domain.Entities.Organization;
using IMS.Domain.Entities.Transfers;
using IMS.Domain.Enums;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace IMS.Application.Features.Transfers.Commands
{
    /// <summary>Creates a draft when Id is 0; otherwise replaces a draft or returned voucher.</summary>
    public class SaveTransferCommand : IRequest<long>
    {
        public DocumentType Type { get; set; }
        public long Id { get; set; }
        public int Version { get; set; }

        /// <summary>Distribution only; a stock issue always leaves the Main Store.</summary>
        public long? FromStoreId { get; set; }
        public long? ToStoreId { get; set; }
        public long? RecipientUserId { get; set; }
        public long? RecipientDepartmentId { get; set; }
        public string? Remarks { get; set; }
        public DateOnly? IssueDate { get; set; }

        /// <summary>Stock issue with Active items: who approves them, from the approver list.</summary>
        public long? ApproverId { get; set; }
        public List<TransferItemInput> Items { get; set; } = new();
    }

    public class TransferItemInput
    {
        /// <summary>The batch chosen to give from.</summary>
        public long LotId { get; set; }
        public decimal Quantity { get; set; }
        public List<string> SerialNumbers { get; set; } = new();
    }

    public class SaveTransferCommandValidator : AbstractValidator<SaveTransferCommand>
    {
        public SaveTransferCommandValidator()
        {
            RuleFor(x => x.Remarks).MaximumLength(1000);
            RuleFor(x => x.ToStoreId).NotNull().When(x => x.Type == DocumentType.StockIssue);
            RuleFor(x => x.IssueDate).NotNull().When(x => x.Type == DocumentType.StockIssue);
            RuleFor(x => x.FromStoreId).NotNull().When(x => x.Type == DocumentType.Distribution);
            RuleFor(x => x).Must(x => (x.RecipientUserId == null) != (x.RecipientDepartmentId == null))
                .When(x => x.Type == DocumentType.Distribution).WithMessage("Select a recipient user or a recipient department.");
            RuleFor(x => x.Items).NotEmpty().Must(i => i == null || i.Count <= 500).WithMessage("At most 500 lines are allowed.");
            RuleFor(x => x.Items).Must(i => i == null || i.Select(l => l.LotId).Distinct().Count() == i.Count)
                .WithMessage("Each batch can be listed only once.");
            RuleForEach(x => x.Items).ChildRules(line =>
            {
                line.RuleFor(l => l.Quantity).GreaterThan(0).LessThan(1_000_000_000).PrecisionScale(18, 3, true);
                line.RuleFor(l => l.SerialNumbers).NotNull();
                line.RuleForEach(l => l.SerialNumbers).NotEmpty().MaximumLength(100);
            });
        }
    }

    public class SaveTransferCommandHandler : IRequestHandler<SaveTransferCommand, long>
    {
        private readonly IApplicationDbContext _context;
        private readonly TransferAccess _access;
        private readonly IDocumentNumberService _numbers;

        public SaveTransferCommandHandler(IApplicationDbContext context, TransferAccess access, IDocumentNumberService numbers)
        {
            _context = context;
            _access = access;
            _numbers = numbers;
        }

        public async Task<long> Handle(SaveTransferCommand request, CancellationToken cancellationToken)
        {
            await _access.EnsureAsync(request.Type, request.Id == 0 ? PermissionActions.Create : PermissionActions.Update);

            StockTransfer? transfer = null;
            if (request.Id != 0)
            {
                transfer = await _access.LoadAsync(request.Type, request.Id, cancellationToken);
                await _access.EnsureCanActOnStoreAsync(transfer.FromStoreId, cancellationToken);
                if (!transfer.IsEditable)
                    throw new BadRequestException($"A voucher in status {transfer.Status} cannot be changed.");
                TransferAccess.EnsureVersion(transfer, request.Version);
            }

            var from = await GetFromStoreAsync(request, cancellationToken);
            await _access.EnsureCanActOnStoreAsync(from.Id, cancellationToken);
            await EnsureRecipientAsync(request, from, cancellationToken);
            var lines = await BuildLinesAsync(request, from.Id, cancellationToken);
            var needsApprovalLines = lines.Any(l => l.Lot.Item.Category.RequiresDistributionApproval);

            if (transfer == null)
            {
                transfer = new StockTransfer
                {
                    Type = request.Type,
                    VoucherNo = await _numbers.NextAsync(
                        request.Type == DocumentType.StockIssue ? "ISS" : "DST", DateTime.UtcNow.Year, cancellationToken)
                };
                _context.StockTransfers.Add(transfer);
            }

            var isIssue = request.Type == DocumentType.StockIssue;
            transfer.FromStoreId = from.Id;
            transfer.ToStoreId = isIssue ? request.ToStoreId : null;
            transfer.RecipientUserId = isIssue ? null : request.RecipientUserId;
            transfer.RecipientDepartmentId = isIssue ? null : request.RecipientDepartmentId;
            transfer.Remarks = string.IsNullOrWhiteSpace(request.Remarks) ? null : request.Remarks.Trim();
            if (isIssue && request.IssueDate.HasValue)
                transfer.CreatedAt = request.IssueDate.Value.ToDateTime(TimeOnly.FromDateTime(DateTime.UtcNow), DateTimeKind.Utc);
            transfer.LastEditedBy = _access.UserId;
            transfer.Version++;

            // Lines are matched by batch, so a kept batch is updated instead of deleted and inserted again.
            foreach (var removed in transfer.Items.Where(i => lines.All(l => l.LotId != i.LotId)).ToList())
                _context.StockTransferItems.Remove(removed);
            foreach (var line in lines)
            {
                var existing = transfer.Items.FirstOrDefault(i => i.LotId == line.LotId);
                if (existing == null)
                {
                    line.Transfer = transfer;
                    line.Lot = null!; // read without tracking; the id is enough
                    _context.StockTransferItems.Add(line);
                }
                else
                {
                    existing.Quantity = line.Quantity;
                    existing.SerialNumbers = line.SerialNumbers;
                }
            }

            // Checked again at dispatch, since a category or the approver list may change meanwhile.
            var needsApproval = isIssue && needsApprovalLines;
            if (needsApproval)
                await IssueApproval.EnsureApproverAsync(_context, request.ApproverId, _access.UserId, cancellationToken);
            transfer.ApproverId = needsApproval ? request.ApproverId : null;

            await _context.SaveChangesAsync(cancellationToken);
            return transfer.Id;
        }

        private async Task<Store> GetFromStoreAsync(SaveTransferCommand request, CancellationToken cancellationToken)
        {
            if (request.Type == DocumentType.StockIssue)
                return await _context.Stores.SingleAsync(s => s.Type == StoreType.Main, cancellationToken);
            return await _context.Stores.FirstOrDefaultAsync(
                    s => s.Id == request.FromStoreId && (s.Type == StoreType.Sub || s.Type == StoreType.Project) && s.IsActive, cancellationToken)
                ?? throw new BadRequestException("Sub-store or project does not exist or is inactive.");
        }

        private async Task EnsureRecipientAsync(SaveTransferCommand request, Store from, CancellationToken cancellationToken)
        {
            if (request.Type == DocumentType.StockIssue)
            {
                if (!await _context.Stores.AnyAsync(s => s.Id == request.ToStoreId && s.Type == StoreType.Sub && s.IsActive, cancellationToken))
                    throw new BadRequestException("Recipient sub-store does not exist or is inactive.");
                if (await _context.Stores.AnyAsync(s => s.ParentStoreId == request.ToStoreId && s.IsActive, cancellationToken))
                    throw new BadRequestException("This sub-store is divided into zones; issue to one of its zones.");
            }
            else if (from.Type == StoreType.Project)
            {
                // Project stock goes only to the people assigned to the project.
                if (request.RecipientUserId == null ||
                    !await _context.ProjectMembers.AnyAsync(m => m.StoreId == from.Id && m.UserId == request.RecipientUserId && m.User.IsActive, cancellationToken))
                    throw new BadRequestException("Project stock can be given only to an active member of the project.");
            }
            else if (request.RecipientUserId != null)
            {
                if (!await _context.Users.AnyAsync(u => u.Id == request.RecipientUserId && u.IsActive, cancellationToken))
                    throw new BadRequestException("Recipient user does not exist or is inactive.");
            }
            else if (!await _context.Departments.AnyAsync(d => d.Id == request.RecipientDepartmentId && d.IsActive, cancellationToken))
            {
                throw new BadRequestException("Recipient department does not exist or is inactive.");
            }
        }

        private async Task<List<StockTransferItem>> BuildLinesAsync(
            SaveTransferCommand request, long fromStoreId, CancellationToken cancellationToken)
        {
            var lotIds = request.Items.Select(i => i.LotId).ToList();
            var lots = await _context.StockLots.AsNoTracking()
                .Include(l => l.Item).ThenInclude(i => i.BaseUnit)
                .Include(l => l.Item).ThenInclude(i => i.Category)
                .Where(l => lotIds.Contains(l.Id))
                .ToDictionaryAsync(l => l.Id, cancellationToken);
            var available = await _context.StockBalances
                .Where(b => b.StoreId == fromStoreId && b.Condition == StockCondition.Good && lotIds.Contains(b.LotId))
                .ToDictionaryAsync(b => b.LotId, b => b.Quantity, cancellationToken);

            var lines = new List<StockTransferItem>();
            foreach (var input in request.Items)
            {
                // A batch that is not in this store is treated like one that does not exist.
                if (!lots.TryGetValue(input.LotId, out var lot) || !available.TryGetValue(input.LotId, out var quantity))
                    throw new BadRequestException("A selected batch is not available in this store.");
                if (input.Quantity > quantity)
                    throw new BadRequestException($"Not enough stock of {lot.Item.Name} ({lot.LotNo}): {quantity:0.###} available.");

                var serials = TransferAccess.NormalizeSerials(input.SerialNumbers);
                TransferAccess.EnsureQuantity(input.Quantity, lot, serials.Count);
                if (serials.Count > 0 && await _context.ItemSerials.CountAsync(s => s.LotId == lot.Id && s.StoreId == fromStoreId
                        && s.Condition == StockCondition.Good && serials.Contains(s.SerialNo), cancellationToken) != serials.Count)
                    throw new BadRequestException($"{lot.Item.Name}: one or more serial numbers are not available.");

                lines.Add(new StockTransferItem { ItemId = lot.ItemId, LotId = lot.Id, Lot = lot, Quantity = input.Quantity, SerialNumbers = serials });
            }
            return lines;
        }
    }
}
